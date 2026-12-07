using MarketBlog;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MarketBlog.Infrastructure;
using System.Security.Claims;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var configuredDataDirectory = Environment.GetEnvironmentVariable("MARKETBLOG_DATA_DIRECTORY");
var dataDirectory = string.IsNullOrWhiteSpace(configuredDataDirectory)
    ? Path.Combine(builder.Environment.ContentRootPath, "App_Data")
    : Path.GetFullPath(configuredDataDirectory);
Directory.CreateDirectory(dataDirectory);
var keyDirectory = Path.Combine(dataDirectory, "keys");
Directory.CreateDirectory(keyDirectory);
var configuredDatabasePath = Environment.GetEnvironmentVariable("MARKETBLOG_DATABASE_PATH");
var databasePath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredDatabasePath)
    ? Path.Combine(dataDirectory, "marketblog.db")
    : configuredDatabasePath);
var configuredLegacyPostsPath = Environment.GetEnvironmentVariable("MARKETBLOG_LEGACY_POSTS_PATH");
var legacyPostsPath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredLegacyPostsPath)
    ? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "posts.json")
    : configuredLegacyPostsPath);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
var connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
builder.Services.AddDbContextFactory<MarketBlogDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton<IPostRepository, EfPostRepository>();

builder.Services.AddAntiforgery();
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/admin/login";
        options.Cookie.Name = "MarketBlog.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MarketBlogDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();
    var skipMigrations = string.Equals(Environment.GetEnvironmentVariable("MARKETBLOG_SKIP_DB_MIGRATIONS"), "true", StringComparison.OrdinalIgnoreCase);
    if (!skipMigrations) await db.Database.MigrateAsync();
    await LegacyPostsImporter.ImportIfNeededAsync(db, legacyPostsPath);
}
app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();
var antiforgery = app.Services.GetRequiredService<IAntiforgery>();
var adminPassword = Environment.GetEnvironmentVariable("MARKETBLOG_ADMIN_PASSWORD");
string E(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "");
string Slug(string text) { var s = Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'); return string.IsNullOrEmpty(s) ? "post" : s; }
string Csrf(HttpContext context)
{
    var tokens = antiforgery.GetAndStoreTokens(context);
    return $"<input type=\"hidden\" name=\"{E(tokens.FormFieldName)}\" value=\"{E(tokens.RequestToken)}\">";
}
async Task<bool> HasValidCsrf(HttpContext context)
{
    try { await antiforgery.ValidateRequestAsync(context); return true; }
    catch (AntiforgeryValidationException) { return false; }
}
string Layout(string title, string body, bool isAdmin = false, string csrfToken = "")
{
    var writerNav = isAdmin
        ? $"<a href=\"/write\" class=\"nav-write\">Write a story <b>↗</b></a><form class=\"nav-session\" method=\"post\" action=\"/admin/logout\">{csrfToken}<button type=\"submit\">Sign out</button></form>"
        : "<a href=\"/admin/login\" class=\"nav-write\">Writer sign in <b>↗</b></a>";
    return $"""<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{E(title)} · Aj Type & Idea</title><link rel="stylesheet" href="/style.css"></head><body><header class="top"><a class="brand" href="/">Aj Type<span>&</span>IDEA</a><nav><a href="/">Explore</a>{writerNav}</nav></header>{body}<footer><span>Aj Type & IDEA</span><span>Good ideas deserve to be read.</span></footer></body></html>""";
}
string ReadTime(string body) => $"{Math.Max(1, (int)Math.Ceiling(body.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length / 200.0))} min read";
string Card(Post p, bool isAdmin, string csrfToken)
{
    var category = string.IsNullOrWhiteSpace(p.Category) ? "Notes" : p.Category.Trim();
    var searchText = string.Join(" ", p.Title, p.Excerpt, p.Content, p.Author, category);
    var actions = isAdmin ? $"<div class=\"admin-actions\"><a href=\"/edit/{p.Id}\">Edit story</a><form method=\"post\" action=\"/delete/{p.Id}\" onsubmit=\"return confirm('Delete this story permanently?')\">{csrfToken}<button type=\"submit\">Delete</button></form></div>" : "";
    return $"""<article class="card" data-category="{E(category)}" data-search="{E(searchText)}"><div class="card-meta"><span class="tag">{E(category)}</span><span>{p.PublishedAt:MMM d, yyyy}</span></div><h2><a href="/p/{E(p.Slug)}">{E(p.Title)}</a></h2><p>{E(p.Excerpt)}</p><div class="byline"><span class="avatar">{E((p.Author.Length > 0 ? p.Author[0] : 'A').ToString().ToUpper())}</span><span>{E(p.Author)} <small>· {ReadTime(p.Content)}</small></span><a class="arrow" href="/p/{E(p.Slug)}">↗</a></div>{actions}</article>""";
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/admin/login", (HttpContext context) =>
{
    if (context.User.IsInRole("Admin")) return Results.Redirect("/");
    return Results.Content(Layout("Writer sign in", LoginPage(Csrf(context), null)), "text/html");
});
app.MapPost("/admin/login", async (HttpContext context) =>
{
    if (!await HasValidCsrf(context)) return Results.BadRequest("Your sign-in form expired. Reload the page and try again.");
    var form = await context.Request.ReadFormAsync();
    if (string.IsNullOrEmpty(adminPassword))
        return Results.Content(Layout("Writer sign in", LoginPage(Csrf(context), "Admin sign-in is not configured on this computer.")), "text/html", statusCode: 503);
    if (!AdminPasswordVerifier.Verify(adminPassword, form["password"].ToString()))
        return Results.Content(Layout("Writer sign in", LoginPage(Csrf(context), "That password did not match. Try again.")), "text/html", statusCode: 401);

    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Admin"), new Claim(ClaimTypes.Role, "Admin")], CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties
    {
        IsPersistent = true,
        ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
    });
    return Results.LocalRedirect("/");
});
app.MapPost("/admin/logout", async (HttpContext context) =>
{
    if (!await HasValidCsrf(context)) return Results.BadRequest("Your sign-out form expired. Reload the page and try again.");
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
}).RequireAuthorization();

app.MapGet("/", async (HttpRequest request, IPostRepository postRepository) =>
{
    var isAdmin = request.HttpContext.User.IsInRole("Admin");
    var csrfToken = isAdmin ? Csrf(request.HttpContext) : "";
    var all = await postRepository.GetAllAsync(); var published = all.Where(p => p.IsPublished).OrderByDescending(p => p.PublishedAt).ToList();
    var cards = published.Count == 0 ? $"<div class='empty'><div class='empty-icon'>✳</div><h2>Your first story starts here.</h2><p>Write something worth sharing, then publish it for the world to read.</p><a class='button' href='{(isAdmin ? "/write" : "/admin/login")}'>{(isAdmin ? "Create your first post" : "Writer sign in")} <span>↗</span></a></div>" : $"<div class='grid'>{string.Join("", published.Select(p => Card(p, isAdmin, csrfToken)))}</div>";
    var categories = published.Select(p => string.IsNullOrWhiteSpace(p.Category) ? "Notes" : p.Category.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToList();
    var storyTools = published.Count == 0 ? "" : $$$"""<section class="story-tools" aria-label="Search and filter stories"><label class="story-search"><span aria-hidden="true">⌕</span><input id="story-search" type="search" placeholder="Search stories, authors, or ideas" aria-label="Search stories"><kbd>/</kbd></label><div class="topic-filters" role="group" aria-label="Filter stories by topic"><button class="topic-chip active" type="button" data-topic="*" aria-pressed="true">All topics</button>{{{string.Join("", categories.Select(c => $"<button class=\"topic-chip\" type=\"button\" data-topic=\"{E(c)}\" aria-pressed=\"false\">{E(c)}</button>"))}}}</div><p class="story-count" aria-live="polite"><strong>{{{published.Count}}}</strong> stories</p><p class="no-matches" hidden>No stories match that search. Try another word or topic.</p></section><script>document.addEventListener('DOMContentLoaded',()=>{const storyCards=[...document.querySelectorAll('.card')],searchBox=document.querySelector('#story-search'),topicButtons=[...document.querySelectorAll('.topic-chip')],countLabel=document.querySelector('.story-count strong'),noMatches=document.querySelector('.no-matches');let activeTopic='*';function filterStories(){const query=searchBox.value.trim().toLocaleLowerCase();let shown=0;for(const card of storyCards){const matchesTopic=activeTopic==='*'||card.dataset.category.toLocaleLowerCase()===activeTopic.toLocaleLowerCase();const matchesQuery=card.dataset.search.toLocaleLowerCase().includes(query);card.hidden=!(matchesTopic&&matchesQuery);if(!card.hidden)shown++;}countLabel.textContent=shown;noMatches.hidden=shown!==0;}searchBox.addEventListener('input',filterStories);topicButtons.forEach(button=>button.addEventListener('click',()=>{activeTopic=button.dataset.topic;topicButtons.forEach(item=>{const selected=item===button;item.classList.toggle('active',selected);item.setAttribute('aria-pressed',String(selected));});filterStories();}));document.addEventListener('keydown',event=>{if(event.key==='/'&&!['INPUT','TEXTAREA'].includes(document.activeElement.tagName)){event.preventDefault();searchBox.focus();}});});</script>""";
    var drafts = isAdmin ? all.Where(p => !p.IsPublished).OrderByDescending(p => p.UpdatedAt).ToList() : [];
    var draftSection = drafts.Count == 0 ? "" : $"<section class='drafts'><h3>Your drafts <span>{drafts.Count}</span></h3><div class='draft-list'>{string.Join("", drafts.Select(p => $"<a href='/edit/{p.Id}'><span>{E(p.Title)}</span><small>Edited {p.UpdatedAt:MMM d}</small><b>→</b></a>"))}</div></section>";
    var notice = request.Query.ContainsKey("saved") ? "Draft saved. Pick it up whenever you’re ready." : request.Query.ContainsKey("deleted") ? "Story deleted." : "";
    var noticeHtml = string.IsNullOrEmpty(notice) ? "" : $"<div class='notice' role='status'><span>{E(notice)}</span><button type='button' aria-label='Dismiss message' onclick='this.parentElement.remove()'>×</button></div>";
    return Results.Content(Layout("Stories for curious minds", $"<main>{noticeHtml}<section class='hero'><div class='eyebrow'><i></i> A HOME FOR YOUR IDEAS</div><h1>Make room for<br><em>good ideas.</em></h1><p>A little corner of the internet for your stories, thoughts, and things worth sharing.</p><a class='button' href='{(isAdmin ? "/write" : "/admin/login")}'>{(isAdmin ? "Start writing" : "Writer sign in")} <span>↗</span></a><div class='hero-note'>YOUR WORDS. YOUR SPACE. OUT IN THE WORLD.</div></section><section class='feed-head'><div><div class='eyebrow'>THE LATEST</div><h2>Fresh off the page</h2></div><span>{published.Count} {(published.Count == 1 ? "story" : "stories")}</span></section>{storyTools}{cards}{draftSection}</main>", isAdmin, csrfToken), "text/html");
});

app.MapGet("/write", (HttpContext context) => { var csrfToken = Csrf(context); return Results.Content(Layout("Write a story", Form(null, csrfToken), true, csrfToken), "text/html"); }).RequireAuthorization();
app.MapGet("/edit/{id:guid}", async (Guid id, HttpContext context, IPostRepository postRepository) => { var p=(await postRepository.GetAllAsync()).FirstOrDefault(x=>x.Id==id); if (p is null) return Results.NotFound(); var csrfToken = Csrf(context); return Results.Content(Layout("Edit story", Form(p, csrfToken), true, csrfToken), "text/html"); }).RequireAuthorization();
app.MapPost("/save", async (HttpRequest req, IPostRepository postRepository) =>
{
    if (!await HasValidCsrf(req.HttpContext)) return Results.BadRequest("Your editor form expired. Reload the page and try again.");
    var f = await req.ReadFormAsync();
    var title = f["title"].ToString().Trim();
    var content = f["content"].ToString().Trim();
    var author = f["author"].ToString().Trim();
    var category = f["category"].ToString().Trim();
    var excerpt = f["excerpt"].ToString().Trim();
    var values = f.ToDictionary(x => x.Key, x => x.Value);
    var errors = PostInputValidator.Validate(title, content, author, category, excerpt);
    var csrfToken = Csrf(req.HttpContext);
    if (errors.Count > 0)
        return Results.Content(Layout("Check your story", FormData(values, errors, csrfToken), true, csrfToken), "text/html", statusCode: 400);
    var posts = await postRepository.GetAllAsync(); var hasId = Guid.TryParse(f["id"], out var id); var post = hasId ? posts.FirstOrDefault(x=>x.Id==id) : null;
    if (post is null) { post = new Post { Id=Guid.NewGuid(), CreatedAt=DateTimeOffset.UtcNow }; posts.Add(post); }
    post.Title=title; post.Content=content; post.Author=author; post.Category=category;
    post.Excerpt=string.IsNullOrWhiteSpace(excerpt) ? (content.Length <= 180 ? content : content[..177] + "...") : excerpt;
    post.Slug=Slug(title); post.UpdatedAt=DateTimeOffset.UtcNow;
    var requestedPublish=f["publish"]=="true"; if(requestedPublish && !post.IsPublished) post.PublishedAt=DateTimeOffset.UtcNow; post.IsPublished=requestedPublish;
    var baseSlug=post.Slug; var n=2; while(posts.Any(x=>x.Id!=post.Id && x.Slug==post.Slug)) post.Slug=$"{baseSlug}-{n++}";
    await postRepository.SaveAllAsync(posts); return Results.Redirect(requestedPublish ? $"/p/{post.Slug}?new=1" : "/?saved=1");
}).RequireAuthorization();
app.MapPost("/delete/{id:guid}", async (Guid id, HttpContext context, IPostRepository postRepository) => { if (!await HasValidCsrf(context)) return Results.BadRequest("Your delete form expired. Reload the page and try again."); var posts=await postRepository.GetAllAsync(); posts.RemoveAll(p=>p.Id==id); await postRepository.SaveAllAsync(posts); return Results.Redirect("/?deleted=1"); }).RequireAuthorization();
app.MapGet("/p/{slug}", async (string slug, HttpRequest req, IPostRepository postRepository) =>
{
    var p=(await postRepository.GetAllAsync()).FirstOrDefault(x=>x.Slug==slug && x.IsPublished); if(p is null) return Results.NotFound();
    var isAdmin = req.HttpContext.User.IsInRole("Admin");
    var csrfToken = isAdmin ? Csrf(req.HttpContext) : "";
    var content=string.Join("<br><br>", E(p.Content).Split("\n\n").Select(x=>x.Replace("\n","<br>")));
    var share=req.Query.ContainsKey("new") ? "<div class='share-banner'>Your story is live. Copy the link and share it with the world. <button onclick='navigator.clipboard.writeText(location.origin+location.pathname).then(()=>this.innerText=\"Copied!\")'>Copy link ↗</button></div>" : "";
    var adminActions = isAdmin ? $"<div class=\"admin-actions article-admin-actions\"><a href=\"/edit/{p.Id}\">Edit story</a><form method=\"post\" action=\"/delete/{p.Id}\" onsubmit=\"return confirm('Delete this story permanently?')\">{csrfToken}<button type=\"submit\">Delete</button></form></div>" : "";
    var body=$"""<main class="article-wrap">{share}<a class="back" href="/">← All stories</a>{adminActions}<div class="article-meta"><span class="tag">{E(string.IsNullOrWhiteSpace(p.Category)?"Notes":p.Category)}</span><span>{p.PublishedAt:MMMM d, yyyy} · {ReadTime(p.Content)}</span></div><h1 class="article-title">{E(p.Title)}</h1><p class="article-excerpt">{E(p.Excerpt)}</p><div class="article-author"><span class="avatar">{E((p.Author.Length > 0 ? p.Author[0] : 'A').ToString().ToUpper())}</span><div><b>{E(p.Author)}</b><small>Author</small></div></div><hr><div class="prose">{content}</div><div class="article-end">✳</div><div class="share-bottom"><div><b>Enjoyed this story?</b><span>Pass it along to someone who'd love it.</span></div><button onclick='navigator.clipboard.writeText(location.href).then(()=>this.innerText="Link copied!")'>Share story ↗</button></div></main>""";
    return Results.Content(Layout(p.Title,body,isAdmin,csrfToken),"text/html");
});

string Form(Post? p, string csrfToken) => FormData(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["id"]=p?.Id.ToString()??"", ["title"]=p?.Title??"", ["content"]=p?.Content??"", ["author"]=p?.Author??"", ["category"]=p?.Category??"", ["excerpt"]=p?.Excerpt??"" }, null, csrfToken, p?.IsPublished??false);
string FormData(Dictionary<string,Microsoft.Extensions.Primitives.StringValues> f, Dictionary<string,string>? errors, string csrfToken, bool isPublished=false)
{
    string V(string k)=>E(f.TryGetValue(k,out var v)?v.ToString():"");
    string Error(string key) => errors is not null && errors.TryGetValue(key, out var message) ? $"<span class=\"field-error\" id=\"{key}-error\">{E(message)}</span>" : "";
    string Invalid(string key) => errors?.ContainsKey(key) == true ? "true" : "false";
    var exists=!string.IsNullOrWhiteSpace(V("id"));
    var summary = errors is { Count: > 0 } ? $"<div class=\"validation-summary\" role=\"alert\"><b>Almost there — please check:</b><ul>{string.Join("", errors.Select(item => $"<li><a href=\"#{item.Key}\">{E(item.Value)}</a></li>"))}</ul></div>" : "";
    return $"""<main class="editor"><a class="back" href="/">← Back to stories</a><div class="eyebrow editor-label"><i></i> THE WRITING ROOM</div><h1>{(exists?"Give it another pass.":"What’s on your mind?")}</h1><p class="editor-intro">A blank page is full of possibility. Start wherever you like.</p>{summary}<form method="post" action="/save" novalidate>{csrfToken}<input type="hidden" name="id" value="{V("id")}"><label for="title">TITLE <span class="required-mark">*</span></label><input class="title-input {(Invalid("title") == "true" ? "invalid" : "")}" id="title" name="title" maxlength="120" aria-invalid="{Invalid("title")}" aria-describedby="title-error" placeholder="Give your story a name…" value="{V("title")}" required>{Error("title")}<div class="form-row"><div><label for="author">YOUR NAME <span class="required-mark">*</span></label><input id="author" name="author" maxlength="60" aria-invalid="{Invalid("author")}" aria-describedby="author-error" placeholder="How readers know you" value="{V("author")}" required>{Error("author")}</div><div><label for="category">TOPIC <span class="optional">OPTIONAL · 40 CHARACTERS</span></label><input id="category" name="category" maxlength="40" aria-invalid="{Invalid("category")}" aria-describedby="category-error" placeholder="Ideas, life, craft…" value="{V("category")}">{Error("category")}</div></div><label for="excerpt">A SHORT INTRO <span class="optional">OPTIONAL · 220 CHARACTERS</span></label><input id="excerpt" name="excerpt" maxlength="220" aria-invalid="{Invalid("excerpt")}" aria-describedby="excerpt-error" placeholder="A one-line preview for the story card" value="{V("excerpt")}">{Error("excerpt")}<label for="content">YOUR STORY <span class="required-mark">*</span></label><textarea id="content" name="content" rows="15" maxlength="50000" aria-invalid="{Invalid("content")}" aria-describedby="content-error" placeholder="The first sentence is the only hard part…" required>{V("content")}</textarea><div class="field-hint"><span>{Error("content")}</span><span id="story-count">{V("content").Length} / 50,000</span></div><div class="form-actions"><a href="/">Cancel</a><button class="button button-draft" type="submit" name="publish" value="false">Save draft</button><button class="button" type="submit" name="publish" value="true">{(isPublished?"Update & publish":"Publish story")} <span>↗</span></button></div>{(exists?"<div class='delete-row'><button form='delete-form' class='delete' type='submit'>Delete this story</button></div>":"")}</form>{(exists?$"<form id='delete-form' method='post' action='/delete/{V("id")}' onsubmit='return confirm(&quot;Delete this story permanently?&quot;)'>{csrfToken}</form>":"")}<p class="privacy-note">Your drafts stay here until you publish them.</p><script>const story=document.getElementById('content'),count=document.getElementById('story-count');story?.addEventListener('input',()=>count.textContent=story.value.length.toLocaleString()+' / 50,000');</script></main>""";
}
string LoginPage(string csrfToken, string? error)
{
    var message = string.IsNullOrEmpty(adminPassword)
        ? "Admin access is not configured yet. Set the MARKETBLOG_ADMIN_PASSWORD environment variable, then restart the app."
        : error;
    var alert = string.IsNullOrEmpty(message) ? "" : $"<div class=\"validation-summary\" role=\"alert\">{E(message)}</div>";
    var disabled = string.IsNullOrEmpty(adminPassword) ? "disabled" : "";
    return $"""<main class="login-wrap"><a class="back" href="/">← Back to stories</a><section class="login-panel"><div class="eyebrow editor-label"><i></i> THE WRITING ROOM</div><h1>Welcome back.</h1><p>Sign in to write, edit, and manage your stories.</p>{alert}<form method="post" action="/admin/login">{csrfToken}<label for="password">ADMIN PASSWORD</label><input id="password" name="password" type="password" autocomplete="current-password" required {disabled}><button class="button" type="submit" {disabled}>Sign in <span>↗</span></button></form></section></main>""";
}
app.Run();






