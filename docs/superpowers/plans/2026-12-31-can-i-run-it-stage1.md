# Can I run it, stage 1 implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: use superpowers:executing-plans, task by task.

**Goal:** a big, visual answer on every game's page and a "Can I Run It?" page that checks any game by name.

**Architecture:** the logic (gauge geometry, the short answer, search, PCGamingWiki parsing) is in Core and tested
there. The app draws it with one set of WPF controls used on both pages.

**Spec:** `docs/superpowers/specs/2026-12-31-can-i-run-it-design.md`

## Global constraints

- `AGENTS.md` applies. GET only, cached, allowlisted hosts, nothing about the PC is sent.
- Answers: "Runs great", "Yes, at minimum", "Only just", "No", "Can't fully tell".
- Never a "yes" when a listed minimum requirement could not be checked.
- Colour is never the only signal. Numbers are formatted with `CultureInfo.InvariantCulture`.
- Search starts after a pause, from three characters.

## Review focus

1. Only recommended specs are published and this PC fails them: the answer is not "No". Test in task 1.
2. A part is many times faster or slower than asked (ratio 40 or 0.01): bars and marks stay between 0 and 1. Task 1.
3. A search answer is HTML, empty or oddly shaped: no results, no exception. Task 2.
4. nl-NL: gauge text uses a decimal point. Task 1.
5. A slow answer arrives after the user picked another game: it is dropped. Guarded in task 3 (no app tests exist).

## Task 1: gauges and the short answer (Core)

Files: create `SpecCheck/Gauges.cs`, `SpecCheck/Answer.cs`, `tests/OptiGame.Tests/AnswerTests.cs`.
Modify `SpecCheck/SpecVerdict.cs`: memory rows carry `NeedValue` and `HaveValue` in GB.

Produces:
`Gauge(Key, Label, Yours, GaugeState State, double Bar, double? MinMark, double? RecMark, string Short)`,
`Gauges.From(SpecReport) -> IReadOnlyList<Gauge>`, `Gauges.Others(SpecReport) -> IReadOnlyList<string>`,
`Answer(AnswerTone Tone, string Headline, string Line)`, `Answer.From(SpecReport) -> Answer`.

- [ ] Tests, watch them fail, implement, pass, commit.

## Task 2: search and PCGamingWiki requirements (Core)

Files: create `Recommend/Requirements.Search.cs`, `SpecCheck/GameCheck.cs`, `tests/OptiGame.Tests/GameSearchTests.cs`.
Modify `SpecCheck/RequirementLevel.cs` (`FromPcgw(wikitext) -> (Minimum, Recommended)`), `SpecCheck/SpecReport.cs`
(`FromLevels`), `Art/ArtService.cs` (`BannerAsync(appId, network)`), CLI `speccheck`.

Produces: `SearchHit(Source, Id, Name)`, `RequirementSource.SearchAsync(term) -> IReadOnlyList<SearchHit>?`,
`GameCheck.ForHitAsync(hit, pc, installed)`, `GameCheck.ForGameAsync(appId, title, pc, installed)`, both returning
`CheckResult(SpecReport Report, string Name, string? SteamAppId, string SourceName)?`.

- [ ] Tests, watch them fail, implement, pass, commit.

## Task 3: result view on the Games page (App)

Files: create `Controls/GaugeBar.cs`, `Controls/AnswerBadge.xaml(.cs)`, `Controls/GaugePanel.xaml(.cs)`,
`ViewModels/VerdictModel.cs`. Modify `GamesViewModel.Verdict.cs`, `Pages/GamesPage.xaml(.cs)`.
The badge sits on the header art; the gauges card sits under the header. The check starts when a game is selected.

- [ ] Implement, build with no new warnings, commit.

## Task 4: "Can I Run It?" page (App)

Files: create `Pages/RunPage.xaml(.cs)`, `ViewModels/RunViewModel.cs`. Modify `MainWindow.xaml(.cs)`, `App.xaml.cs`
(`--page run`), `AGENTS.md` (rule 7), `README.md`, `CHANGELOG.md`.

- [ ] Implement, build, all tests, look at both pages on screen with `--no-auto --data-dir <temp>`, commit, open PR.
