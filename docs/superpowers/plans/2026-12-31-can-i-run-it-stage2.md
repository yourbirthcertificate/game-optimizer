# Can I run it, stage 2: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.

**Goal:** Wanted games, pasted requirements, a saved picture, PCGamingWiki as fallback with a disagreement note, and a
real Direct3D check in place of the DirectX estimate.

**Architecture:** All logic in `OptiGame.Core/SpecCheck` with tests; the app adds two tabs to "Can I Run It?" and a
report card that is drawn to a PNG.

**Spec:** `docs/superpowers/specs/2026-12-31-can-i-run-it-design.md`, stage 2.

## Global constraints

- `AGENTS.md`: no new packages, user-facing text in sentence case with no em dashes, numbers to text in
  `InvariantCulture` with an nl-NL test, saved data only in the data folder.
- Network: GET only, Steam app ids, exact titles and typed words only, cached, off in offline mode.
- Saved files are written with `DurableFile.Replace`.
- Ported behaviour follows Game Spec Check's `paste.py`, `userdata.py`, `checks.py` and `compare.disagreements`.

## Review focus

- A damaged `wanted.json` is set aside under another name, never silently emptied.
- Pasted text with no headings, no labels or nothing usable gives a clear message, never a "yes".
- A game Steam lists nothing for must say it used PCGamingWiki.
- Offline: cached answers only, no error dialogs.
- A PC where Direct3D cannot be asked falls back to the estimate.

### Task 1: Wanted games (Core)

**Files:** create `SpecCheck/Wanted.cs`, `tests/OptiGame.Tests/WantedTests.cs`.

**Produces:** `record PastedLevel(Dictionary<string,string> Fields, string Raw)`;
`record WantedGame(string Id, string Title, string Source, string? Ref, DateTime AddedUtc, PastedLevel? Minimum, PastedLevel? Recommended)`;
`WantedList.Load()`, `.Items`, `.Add(SearchHit)`, `.AddPasted(title, min, rec)`, `.Remove(id)`, `.Problem`.

Tests: `Saved_games_come_back`, `The_same_store_game_is_saved_once`, `Pasted_requirements_keep_their_fields`,
`A_damaged_file_is_set_aside_not_overwritten`, `The_list_stops_at_500`.

### Task 2: Pasted requirements (Core)

**Files:** create `SpecCheck/Pasted.cs`, `tests/OptiGame.Tests/PastedTests.cs`; make `RequirementLevel.Labels` internal.

**Produces:** `record PasteRead(Dictionary<string,string> Fields, string Raw, List<string> Uncertain, List<string> Unused)`;
`Pasted.Read(text) -> (PasteRead? Minimum, PasteRead? Recommended)`; `Pasted.Level(PastedLevel?) -> RequirementLevel?`.

Tests: `Headings_split_minimum_from_recommended`, `Labelled_lines_are_taken_as_written`,
`Unlabelled_lines_are_marked_as_guesses`, `Video_memory_is_not_taken_for_the_card`,
`Text_with_nothing_usable_reads_as_nothing`, `A_level_with_no_fields_is_not_compared`.

### Task 3: Fallback and disagreements (Core)

**Files:** modify `SpecCheck/GameCheck.cs`, `Recommend/Requirements.Search.cs`; create `SpecCheck/SecondOpinion.cs`,
`tests/OptiGame.Tests/FallbackTests.cs` (seeded cache files, network off).

**Produces:** `CheckResult.Note`; `RequirementSource.PcgwTitleAsync(appId)`;
`SecondOpinion.Differences(SpecReport steam, SpecReport wiki) -> IReadOnlyList<string>`;
`GameCheck.DifferencesAsync(CheckResult, LocalSpecs, installed)`.

Tests: `A_game_Steam_lists_nothing_for_uses_PCGamingWiki_and_says_so`, `Steam_is_kept_when_it_lists_parts`,
`Different_memory_amounts_are_reported`, `Parts_of_similar_speed_are_not_a_disagreement`,
`Much_faster_parts_are_reported`, `Differences_use_a_decimal_point_under_a_decimal_comma`.

### Task 4: Direct3D check (Core)

**Files:** create `SpecCheck/DirectXProbe.cs`, `tests/OptiGame.Tests/DirectXProbeTests.cs`; modify
`SpecCheck/LocalSpecs.cs`, `SpecCheck/SpecVerdict.cs` (the row says tested or estimated).

**Produces:** `DirectXProbe.Version(int? d3d12, int? d3d11) -> int?`; `record Adapter(string Name, bool Software, int? DirectX)`;
`DirectXProbe.Pick(adapters, gpuName) -> int?`; `DirectXProbe.Adapters()` (cached, empty on failure);
`LocalSpecs.DirectXTested`.

Tests: `Feature_levels_map_to_a_DirectX_version`, `The_adapter_matching_the_card_is_used`,
`Software_adapters_are_ignored`, `An_unmatched_card_is_left_to_the_estimate`, `Asking_Direct3D_does_not_throw`.

### Task 5: App

**Files:** modify `Pages/RunPage.xaml(.cs)`, `ViewModels/RunViewModel.cs`, `ViewModels/VerdictModel.cs`,
`Controls/GaugePanel.xaml`, `Pages/GamesPage.xaml(.cs)`; create `ViewModels/RunViewModel.Wanted.cs`,
`ViewModels/RunViewModel.Paste.cs`, `Controls/ReportCard.xaml(.cs)`, `Controls/ReportImage.cs`.

- Tabs on "Can I Run It?": "Check a game", "Wanted", "Paste requirements". The result view stays under all three.
- "Save to wanted" and "Save image" under the result; the Games page gets "Save image".
- The Wanted tab checks each saved game in turn and shows its answer; opening one shows the full result.
- Paste: read, correct the fields (guesses are marked), compare, save.
- The result shows the fallback note and, a moment later, where PCGamingWiki differs.

Verify: build with no new warnings, draw each tab and a saved report off screen, then tests, README, CHANGELOG,
commit and pull request on top of `feature/can-i-run-it`.
