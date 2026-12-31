# Can I run it: Game Spec Check inside OptiGame+

Date: 2026-12-31. Status: approved; stages 1 and 2 built.

Changed after the author tried it (same day): the answer is a full-width strip under the art, not a box on it; a fifth
answer, "Yes, it runs", covers a game at least 1.5x over the minimum whose recommended specs can't be checked or are
missing; the Games page has a one-row toolbar, folded filters and a narrower list.

## Why

"Can this PC run it?" should be answered inside OptiGame+, for games you own and games you are thinking about, and the
answer should be obvious at a glance. Stage 1 (PR 32) ported the comparison but shows it as a block of text behind a
button.

## Goals

- Everything Game Spec Check does is available in OptiGame+.
- Owned games show the answer on their page without a button.
- A new "Can I Run It?" sidebar page checks any game by name.
- The answer is big, coloured and uses the game's art. Each part shows by how much it passes or fails.

## Non-goals

- Predicting frame rates or graphics settings.
- Importing saved profiles or wanted games from the old app's data folder.
- An SVG report. The report is a PNG.

## Anti-goals

- A wall of text.
- An answer that says "yes" when a listed requirement could not be checked.

## The look

One result view, used on both pages:

1. **Banner:** key art, the game's name, a large coloured answer and one line naming what holds you back.
2. **Gauges:** graphics, processor, memory and video memory. The bar is this PC. Two marks show minimum and
   recommended. Beside it, a short result such as "1.7x needed" or "8 GB short", measured against recommended when it is
   listed and minimum otherwise.
3. **One line** for Windows, DirectX and storage, and a "Full requirements" expander with the publisher's wording and
   what could not be checked.
4. **Actions:** save to wanted, save image.

The "Can I Run It?" page has, from top to bottom: which PC is being checked, a search box, the result view, and three
sections for wanted games, upgrades and pasted requirements.

Answers: "Runs great" (meets recommended), "Yes, at minimum", "Only just" (close), "No", "Can't fully tell". Green,
amber, amber, red and grey, always with an icon and words so colour is never the only signal.

Art comes from the existing art service. Without key art the banner shows the game's icon on a plain background.

## Approaches

| Approach | Trade-off |
|---|---|
| Rewrite in C# inside the app, in stages (picked) | Most work. One native app, one look, no Python. |
| Ship the Python app and show its web page inside OptiGame+ | Little work. Two user interfaces and a second runtime. |

For the look, the author saw a poster, a giant yes or no, and gauges, and picked the first mock-up combined with the
poster and the gauges.

## Stages

Each is its own pull request, in this order.

1. Result view (banner and gauges) on the Games page, shown when a game is selected. New "Can I Run It?" page with
   search by name through Steam and PCGamingWiki. Games without a Steam app id are matched by exact title.
2. Wanted games, pasted requirements, save image, PCGamingWiki as fallback with a note when the sources disagree, and
   a Direct3D probe in place of the DirectX estimate.
3. Saved PC profiles, "what if I upgrade" and the comparison of several profiles across games.
4. On the Games page: a badge per game, a "can't run" filter and "check all". The missing sources (Xbox, EA, Ubisoft
   Connect, Battle.net, itch.io, installed programs, Start menu) and a Play button. Then remove the link to the old app.

## Network

The typed name is sent to Steam and PCGamingWiki, after a short pause and from three characters up. Nothing about the
PC is sent. Requests are GET, cached, spaced at least 1.5 seconds apart for Steam, and off in offline mode.
`AGENTS.md` rule 7 gets one added case: text the user types into this search box.

## Constraints

The safety rules and conventions in `AGENTS.md` apply. Discovery only reads. Saved data goes in the data folder. Tests
use fixtures and temporary folders, and numbers are tested under nl-NL.

## Left to the builder

Gauge scale, spacing, animation, how the three sections are switched, cache lengths, and the layout of the saved image.
