# Can I run it, stage 4: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.

**Goal:** Say on the Games page which games this PC can run, start them from there, drop the link to the old app, and
find games from the other launchers.

**Spec:** `docs/superpowers/specs/2026-12-31-can-i-run-it-design.md`, stage 4. Two branches: the Games page
(`feature/can-i-run-it-stage4`), then the sources (`feature/find-more-games`), so the riskier half can wait.

## Global constraints

- `AGENTS.md` conventions and safety rules. Nothing in a test starts a game or reads the real registry.
- Sources are new files in `Library/`; `LibraryScanner` gets registry lines only.
- Ported behaviour follows Game Spec Check's `specbench/discovery`.

## Review focus

- The live side boosts, and can close apps, when a game from the library runs. A program that is not a game must never
  join the library without the person choosing it.
- Play starts only a launcher's own action, or an exe inside the game's folder. Stored text is never run as a command.
- A badge from before a hardware change must not be shown.
- A missing or broken launcher record skips that record, not the scan.

### Task 1: Badges (Core)
`SpecCheck/Badges.cs`: `Badge(Tone, Headline, Line, CheckedUtc)`, `BadgeStore.Load(pcKey)`, `Get`, `Set`, `Save`;
`LocalSpecs.Key`. File `verdicts.json`, a cache: unreadable or for other hardware means empty; 30 days old means gone.

### Task 2: Play (Core)
`GameInfo.Launch`, `Library/GameLauncher.cs`: `Command(game)` returns a `ProcessStartInfo` or null. Steam, Epic and GOG
set the action.

### Task 3: Games page (App)
Badge on each row, "Check all" with Stop, a "Can't run" filter, Play, and no more Game Spec Check link (app, CLI,
README).

### Task 4: More sources (second branch)
`Library/ScanEnv.cs`, `Library/Launchers.cs` (Xbox, EA, Ubisoft Connect, Battle.net, itch.io by install receipt),
`Library/Suggestions.cs` (installed programs and Start menu shortcuts, offered and never added on their own).
