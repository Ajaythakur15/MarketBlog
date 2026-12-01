Feature: Blog publishing
  As a blog writer
  I want to publish stories and keep drafts private
  So that I can share finished ideas with readers

  @MB-UI-017 @positive @regression
  Scenario: A published story is readable and discoverable
    Given I am signed in as a writer
    When I publish a story titled "BDD acceptance story"
    Then the published story is readable
    When I sign out and search for my story
    Then I see my story without editing controls

  @MB-UI-018 @negative
  Scenario: An invalid password does not sign in
    Given I am on the writer sign-in page
    When I attempt to sign in with an invalid password
    Then the sign-in page reports an incorrect password

  @MB-UI-019 @regression
  Scenario: A saved draft remains private to visitors
    Given I am signed in as a writer
    When I save a draft titled "BDD private draft"
    And I sign out
    Then a visitor cannot open the draft

  @MB-UI-020 @negative @edge-case
  Scenario: A writer cannot publish a story without required fields
    Given I am signed in as a writer
    When I try to publish an empty story
    Then required story fields are reported

  @MB-UI-021 @regression
  Scenario: A reader can recover from an empty search result
    Given I am signed in as a writer
    When I publish a story titled "BDD searchable story"
    And I sign out
    When I search for a phrase with no matches
    Then the no-matches message is shown
    When I search again for my story
    Then I see my story without editing controls

  @MB-UI-022 @regression
  Scenario: A reader can filter stories by topic and reset the filter
    Given I am signed in as a writer
    When I publish stories in two topics
    And I sign out
    When I filter to the first topic
    Then only the first topic story is shown
    When I reset topic filters
    Then both topic stories are shown
