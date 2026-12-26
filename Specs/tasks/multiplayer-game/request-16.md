# Request 16: second phone test (2026-12-26)

Feedback from testing `Name_Place_Thing-feedback-test.apk` (request 15, groups A–D) on a phone. Grouped by topic. These add to request 15; where they conflict, this file wins.

## A. Host passing, kick and alarm

- **Leaving host doesn't wait for the hand-over.** When the host leaves (Quit, Leave, back to the menu, or closing the room screen), they go straight to wherever they chose. They never see a "passing host" / "transferring" screen or wait for it; the hand-over to a new host finishes in the background for the remaining players.
- **Host passing also survives a silent drop.** When the host drops (closes the app, loses network, or puts the app in the background or locks the phone long enough to time out), the remaining players carry on: a new host is picked and the match continues without anyone having to press anything, and without a blocking screen beyond a short, non-modal "Host changed" notice. On Android, a host whose app is paused must not leave the room stuck: clients must detect the silent host and hand over. If the old host comes back, they rejoin as a normal player with their points (existing rejoin rules).
- **Kick at any time, from a players panel.** The host can kick any player at any phase: waiting room, letter draw, writing, review, standings and final results. The host gets a **Players** button in the bottom navigation bar, to the left of Game, that opens a panel listing every player (avatar, name, points, connection state) with a kick button for each. Kick keeps the two-tap confirm and the existing kick rules (ban, answers kept for the round). Clients do not see the Players button.
- **Alarm only in writing.** The `alarm` sound plays only when writing time (or the hurry-up countdown) runs out. Review, standings and other timers do not play the alarm. The last-10-seconds `beep` stays on every timer.

## B. Look and layout

- **Cards are opaque and a bit darker.** The background cards/containers behind screens and sections are fully opaque and a little darker than now, so the game background does not show through. (The host already set the main frame to an opaque grey in the scene; build on that look.)
- **Nothing at the top goes out of bounds.** All top UI (room code, Quit, banners, headers) stays inside the screen and the phone's safe area (notch, status bar, rounded corners) on every phone shape.
- **Fixed banners.** The title banner at the top of the waiting room, chat and Past rounds screens stays put; only the content below it scrolls.
- **Room list doesn't flicker.** The automatic refresh of the public room list updates rows in place; the screen must not flash or rebuild while rooms are shown.
- **No plain font.** The UI does not use the default/plain font anywhere (labels, fields, placeholders, lists, chat, notices). Use the game's fonts: the heading font for headings and buttons and the game's body font for the rest.
- **No "Saved" / "Saving" text.** The writing screen's category cards show only the answer chips (tags) and the + Answer button. The "Saved" and "Saving…" status lines are removed everywhere; saving stays silent. Real problems (such as an answer not starting with the letter) still show their message.
- **Clock icon.** All clock symbols use the stopwatch art in `Assets/Game/UI/Art/Shared/Playful Glossy Stopwatch Icon.png` (timers, hurry-up animation, nav bar icon where it shows a clock).

## C. Review scores and round history

- **Score so far in review.** The "score so far" shown during review gets a proper game UI (ranked rows with avatar, name, points and change this round), not plain text.
- **Past rounds history.** Opening one past round shows an interactive view, not plain text: pick a category and a player (tabs or chips) and see that player's answers for that category, with their marks and points. Also a quick way to see everyone's answers for one category.
