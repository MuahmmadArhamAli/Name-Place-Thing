# QA: request 15 group D, feedback, animation and audio (2026-12-25)

Scope: `Specs/tasks/multiplayer-game/request-15.md` section D. Branch `feat/phone-feedback`. Tested in the Unity 6000.0.68f1 editor (Game view 1080x2400 portrait) with the main editor as host ("Arham") and three MPPM clones as clients ("Ava", "Ben", "Cid"), over three live matches:

- Match 1: 2 rounds, 30 s writing, hurry-up 15 s, 10 s review. Round 1: writing ran out. Round 2: Ava pressed Done (hurry-up), final standings with distinct scores.
- Match 2: 1 round, 120 s writing, hurry-up 15 s. Ava pressed Done, so the hurry-up countdown ended writing. Final standings with ties (1, 1, 3, 3).
- Match 3: 1 round, 30 s writing, no hurry-up, nobody answered. Final standings: a four-way tie for 1st. Used to check the client-side sound cues after the review fix (see "Problems found").

Screenshots: `Specs/Issues/screenshots/r15-feedback/` (Game view captures taken in Play with `ScreenCapture`, mid-animation, by a watcher that fired at fixed times after each animation started).

## Result per item

| # | Item | Result | Seen in |
|---|------|--------|---------|
| 1 | Hurry-up start: a prominent clock animation for everyone | Done. When the round's stage turns HurryUp, a copy of the writing clock pops into the middle of the screen (0.35 s, overshoot), shakes for 0.7 s while its hand races once round, with "HURRY UP!" under it, over a light dim. Then it shrinks into the header clock, which is hidden until the copy lands. It never blocks touches, so players keep typing. It plays once per round. A late or returning player sees it only if hurry-up started at most 2 s ago (`HurryUpAlertMotion.LATE_SECONDS`, from `serverTime - HurryUpStartedAt`). On the chat or history page it fades where it is instead of flying to the hidden header. In match 1 and match 2 all four players showed it in the same frame: clients at 365.84–365.85 s and 175.53–175.54 s. | `strip-hurry-match2.png`, `hurry-alert-mid.png` |
| 2 | Final standings: podiums with animation and fireworks; others in a list | Done. On FinalStandings a podium sits above the score rows. The order is 2nd, 1st, 3rd, so 1st is always centred and tallest (gold, silver and bronze blocks). Pedestals rise 3rd → 2nd → 1st; each place's avatars drop in with a bounce, the names and points fade in, and the crown pops on 1st. Fireworks then go off from every occupied pedestal for about 5 s: 7 rockets for 1st and 4 each for 2nd and 3rd. Each rocket bursts into 22–30 coloured sparks with gravity and fade. They are pooled UI images, because the canvas is Screen Space Overlay and a ParticleSystem would not draw over it. Everyone else is listed under "Everyone else" with the normal score rows, and the trophy steps aside on the final screen. Ties use the competition ranks from scoring (1, 1, 3): tied players share a pedestal, up to 3 per pedestal, and any further tied players go to the list with their rank. A rank nobody holds leaves its pedestal empty but in place. Fewer than 3 players works the same way. | `strip-podium-match2-tie.png`, `podium-tie-fireworks.png`, `podium-match1-fireworks.png`, `podium-match1-everyone-else.png`, `podium-four-way-tie-overflow.png` |
| 3a | `beep` each second at 10 s or less on every timer | Done for writing, hurry-up, review and the scoreboard countdown. Each second from 10 to 1 beeps once; 0 and ∞/waiting are silent. The beeps come from one decision object (`TimerSoundCues`) that follows whichever clock is on screen. `RenderClock` draws one screen's clock at a time, so two timers can never beep together. Each countdown is keyed by phase, round and category. A second beeps only if it is lower than any second already beeped for that key, so a re-render, a re-sent snapshot or a host migration that nudges the deadline back up cannot repeat a beep. Beeps are also at least 0.5 s apart. | logs below |
| 3b | `beep` per drawn letter, pitch falling as the draw slows | Done. Each letter of the draw beeps; pitch goes from 1.6 down to 0.85 as the interval lengthens, and the picked letter beeps at 0.7. If a slow frame passes several letters, they make one beep. | logs below |
| 3c | `alarm` when time runs out | Done for writing (WritingDeadline), hurry-up (HurryUpDeadline) and each review category. It plays once per countdown. The scoreboard is silent at its end: the letter draw follows at once. A countdown that ends early (everyone Done or the end vote) is silent, and so is one the player never saw running, such as a late joiner. | logs below |
| 3d | One owned audio system | `Audio/Core/SoundSystem` (namespace `NamePlaceThing.Audio`) is a component on `BootstrapSystem/UI/Sound`, owned and initialized by `BootstrapUiSystem`. It has 6 beep voices (round robin, each with its own pitch) and 1 alarm voice, 2D. The clips moved to `Assets/Game/Audio/Art/Sounds/` (GUIDs kept, mono, decompress on load, preloaded). `Assets/Audio` and its `.meta` are gone. There is no mute toggle (optional, not added). | — |

## Sound logs (`SoundSystem` logging switched on in the test; times are each player's `realtimeSinceStartup`)

Match 1, host, round 1 writing ran out, then review and scoreboard (letter-draw lines left out):

```
[Sound] t=295.22 clip=beep pitch=1.00 reason=writing:1 10s
... one per second ...
[Sound] t=304.22 clip=beep pitch=1.00 reason=writing:1 1s
[Sound] t=305.23 clip=alarm pitch=1.00 reason=writing:1 time up
[Sound] t=307.25 clip=beep pitch=1.00 reason=review:1:a6cd… 1s
[Sound] t=308.23 clip=alarm pitch=1.00 reason=review:1:a6cd… time up
... each review category: beeps, one alarm ...
[Sound] t=328.30 clip=beep pitch=1.00 reason=results:1 10s
... 9 … 1, no alarm ...
[State] t=338.34 Ongoing round 2 Open
```

Match 1, host, letter draw of round 1 (pitch falls step by step; before the one-beep-per-frame fix the background editor's slow frames bunched letters):

```
[Sound] t=273.60 clip=beep pitch=1.60 reason=letter draw
... 1.59, 1.58, 1.55, 1.47, 1.35, 1.28, 1.18 ...
[Sound] t=274.62 clip=beep pitch=1.04 reason=letter draw
[Sound] t=274.90 clip=beep pitch=0.70 reason=letter draw pick
```

Match 3, client Ava, after the fixes (stand-in clips, see limits). The draw is evenly spaced, and every time-up alarm sounds once:

```
[Sound] t=358.14 clip=beep (stand-in) pitch=1.60 reason=letter draw
[Sound] t=358.45 clip=beep (stand-in) pitch=1.57 reason=letter draw
[Sound] t=358.70 clip=beep (stand-in) pitch=1.40 reason=letter draw
[Sound] t=358.96 clip=beep (stand-in) pitch=0.96 reason=letter draw
[Sound] t=359.21 clip=beep (stand-in) pitch=0.70 reason=letter draw pick
... writing:1 10s … 1s ...
[Sound] t=390.09 clip=alarm (stand-in) reason=time up (now showing review:1:1991…)
[State] t=390.11 Review round 1 Locked lock WritingDeadline
... 6 review categories: one alarm each ...
[Sound] t=408.14 clip=alarm (stand-in) reason=time up (now showing final)
[State] t=408.16 FinalStandings
```

Each client's beeps were counted per countdown and second: no second repeated on the host or any client (`uniq -d` empty).

Match 2, host, hurry-up countdown ended writing:

```
[Sound] t=180.78 clip=beep pitch=1.00 reason=writing:1 10s
... 9 … 1 ...
[Sound] t=190.79 clip=alarm pitch=1.00 reason=time up (now showing writing:1)
[State] t=190.84 Review round 1 Locked lock HurryUpDeadline
```

Edit-mode check of `TimerSoundCues` (7 scripted cases, all as intended):

1. 12 → 0 rendered three times each: 10 beeps, 1 alarm.
2. Deadline nudged 5, 4, 5, 4, 3: 3 beeps.
3. Writing ended 20 s early, then review shown: no alarm.
4. Switch to review at 1 s left (client lag): alarm.
5. Late joiner whose first view is already locked: silent.
6. Scoreboard end: silent.
7. Switch 10 s after a deadline: silent.

## Problems found and fixed during the test

- **"HURRY UP!" ran off the screen.** It was 72 pt on a canvas 360 units wide. It is now auto-sized at 24–44 pt in a 300-unit box, and the big clock is 200 units instead of 260 (`strip-hurry-match1-before-fix.png` → `strip-hurry-match2.png`).
- **Pedestals looked like capsules.** The pill sprite's 9-slice corners were full size. The corners are now a quarter size, so the pedestals read as blocks (`strip-podium-match1-before-fix.png` → `strip-podium-match2-tie.png`).
- **Fireworks were too small.** Bigger sparks and more of them, higher rockets, and more rockets per place.
- **Letter-draw beeps bunched on slow frames.** Several letters passed in one frame each beeped. Now one beep per 30 ms.
- **Missed alarms on clients (independent code review).** The host often moves the match on (writing → review, review category → next category or final) before a client's clock has shown 0. The client then switched countdowns without an alarm; on the host it depended on update order. Each followed countdown now keeps its deadline. When the screen moves to another countdown, the alarm plays if the old one was seen running and the switch is within 0.75 s before to 3 s after its deadline. The final screen is followed too, so the last review category alarms. Match 3 shows every client alarm arriving this way.
- **Double beep at the start of a client countdown.** A client's clock can settle from 4 to 3 within a frame. Countdown beeps are now at least 0.5 s apart.
- **Hurry-up alert left over when writing ends during it** (code review). The alert completes when the round locks or writing leaves the screen.

## Checks

- Compile: 0 errors (warnings only the two existing `SessionSystem` CS0414).
- `Specs/Issues/lobby-fixes-harness`: 135 passed, 0 failed.
- `Specs/tasks/gameplay-fixes-2026-12-24/checks`: 92 passed, 0 failed.
- APK: `Builds/Android/Name_Place_Thing-feedback-test.apk`, development build (21:58, 98 MB, 0 errors), with groups A–D and every fix listed above.

## Not verified / limits

- **Clients' real audio in the editor.** The MPPM clones' read-only asset database had not imported the mp3s at their new path ("Asset Database is set to Read Only, but it has found out-of-date assets"), so their `Beep`/`Alarm` references were empty in Play mode and they played nothing in matches 1–2. This is a clone-only artifact: the main editor played and logged the real clips, and the scene reference is the same for every build. For match 3 the clones were given silent stand-in clips at runtime, so the client cue logic could be logged. Hearing the sounds on a phone, including their volume and pitch range, is left for the device test with the APK.
- **Late or rejoining player inside the 2 s hurry-up window.** Not driven live: a mid-round rejoin needs a dropped connection. The code path is the same `Present` call with `serverTime - HurryUpStartedAt`, and the alert never replays for a round already seen (`_seenRound` survives a reconnect and is cleared only on leaving the room or between matches).
- **Host migration.** No migration was run in this session. Dedupe does not depend on who hosts: countdown keys are round and category ids, and beeps only go down in seconds.
- **Podium with exactly 2 players.** Not run live; it is the empty-pedestal case seen in match 2 (rank 2 empty).

## Files

- New: `Audio/Core/SoundSystem.cs`, `Audio/Art/Sounds/beep.mp3`, `alarm.mp3`; `UI/Core/HurryUpAlertMotion.cs`, `PodiumView.cs`, `FireworksMotion.cs`, `TimerSoundCues.cs`, `TimerCue.cs`; `UI/Interfaces/IRoundIntroMotionHandler.cs`.
- Changed: `UI/Core/BootstrapUiSystem.cs` (sound cues on all three clocks, hurry-up alert, podium wiring, Sounds region), `UI/Core/RoundIntroMotion.cs` (letter beeps through `IRoundIntroMotionHandler`), `Scenes/Bootstrap.unity` (`UI/Sound` object with `SoundSystem` and its clips; `BootstrapUiSystem.Sound`, `PodiumCrown`).
