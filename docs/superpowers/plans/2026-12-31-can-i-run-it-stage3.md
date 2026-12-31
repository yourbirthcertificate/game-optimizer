# Can I run it, stage 3: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task by task.

**Goal:** Save other PCs or planned parts, check any game against one, and compare up to five across installed and
wanted games.

**Spec:** `docs/superpowers/specs/2026-12-31-can-i-run-it-design.md`, stage 3.

## Global constraints

- `AGENTS.md` conventions, as in the stage 2 plan. Saved data: `pcs.json` in the data folder.
- "Profiles" already means quality profiles in this app, so these are "saved PCs".
- Ported behaviour follows Game Spec Check's `planner.py` and `specs.with_overrides`.

## Review focus

- A result for a saved PC must never look like a result for this PC, on screen or in a saved picture.
- A part that is not in the speed table is said to be unknown, never guessed.
- An answer that could not be fully checked is never counted as a gain.
- A long comparison can be stopped and shows how far it is.

### Task 1: Saved PCs (Core)

`SpecCheck/SetAsideFile.cs` (shared load and save, also used by `Wanted.cs`), `SpecCheck/PcBuilds.cs`,
`LocalSpecs.With(PcBuild)`. Tests in `PcBuildTests.cs`: `Saved_PCs_come_back`, `Saving_again_replaces`,
`At_least_one_part_is_needed`, `The_list_stops_at_50`, `Blank_parts_are_this_PCs`,
`A_swapped_card_is_not_called_tested_and_takes_memory_from_its_name`, `An_unknown_part_stays_unknown`.

### Task 2: What an upgrade changes (Core)

`SpecCheck/Upgrade.cs`: `enum UpgradeChange`, `Upgrade.Compare(SpecReport before, SpecReport after)`,
`Upgrade.Words(change)`. `GameCheck.LevelsAsync` so one lookup serves every PC. Tests in `UpgradeTests.cs`, one per
change and `Partly_checked_is_never_a_gain`.

### Task 3: App

A "Check against" picker on "Can I Run It?" with a notice when it is not this PC, the PC named on the saved picture,
and an "Upgrades" tab: saved PCs with a form that shows how each part was read, and a comparison across installed and
wanted games with progress and Stop.

Verify as in stage 2, then README, CHANGELOG and a pull request on top of `feature/can-i-run-it-stage2`.
