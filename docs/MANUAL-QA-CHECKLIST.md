# MarketBlog manual QA checklist

Use this checklist in a non-production environment. Record **Pass**, **Fail**, or **Blocked**, tester, run date, browser/device, and a screenshot or note. Do not mark a case passed just because an automated test passed.

| ID | Type | Manual check | Expected result | Status / evidence |
|---|---|---|---|---|
| MAN-001 | Visual | Open the home page at 320px, 768px, and 1440px widths. | Navigation, cards, search, topic filters, editor, and footer remain usable without horizontal overflow. | Not run |
| MAN-002 | Accessibility | Navigate the home page and editor using only Tab, Shift+Tab, Enter, Space, and Escape. | Focus stays visible and follows a sensible order; dialogs can be cancelled with keyboard. | Not run |
| MAN-003 | Accessibility | Inspect headings, form labels, required-field errors, and live status with a screen reader. | Controls have understandable names; validation and status changes are announced. | Not run |
| MAN-004 | Visual / regression | Review home, sign-in, editor, validation, empty-search, and article pages in supported browsers. | Typography, contrast, spacing, and interactive states are consistent and readable. | Not run |
| MAN-005 | Exploratory | Try punctuation, emoji, non-Latin text, whitespace, line breaks, and pasted long text in story fields. | Input is handled without broken layout, lost text, or application error; limits are communicated clearly. | Not run |
| MAN-006 | Security | Try HTML-like strings in title, author, topic, excerpt, and content. | User input is rendered safely as text and cannot execute markup. | Not run |
| MAN-007 | Resilience | Stop the app during a local write in a disposable test directory, then restart and inspect saved posts. | App recovers cleanly; valid prior data remains readable and no partial/corrupt post is presented. | Not run |
| MAN-008 | Security / configuration | Start without `MARKETBLOG_ADMIN_PASSWORD` and attempt writer sign-in. | App clearly reports that admin access is not configured and does not grant access. | Not run |
| MAN-009 | Browser / clipboard | Use the story share/copy control with clipboard permission allowed and denied. | Success is clear when copying works; denial does not break reading or navigation. | Not run |
| MAN-010 | UX | Use browser back/forward after sign-in, save, publish, edit, and sign-out. | User sees a coherent page and protected actions remain protected after sign-out. | Not run |
| MAN-011 | Data | Restart using the same disposable `MARKETBLOG_DATA_DIRECTORY`. | Published stories and drafts remain available according to their visibility rules. | Not run |
| MAN-012 | Operational | Check `/health` after starting the test/deployed build. | Endpoint returns a healthy status without exposing secrets or post contents. | Not run |

## Manual execution record

| Field | Value |
|---|---|
| Environment | |
| Build / commit | |
| Tester | |
| Run date | |
| Browser and version | |
| Device / viewport | |
| Failed or blocked IDs | |
| Evidence location | |

