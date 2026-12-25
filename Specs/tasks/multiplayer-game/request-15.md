# Request 15: phone-test feedback (2026-12-25)

Feedback from the first test of the release APK on a phone, plus rule decisions. Grouped by topic. These replace the earlier rules named below.

## A. Rules and responsiveness

- **Writing time can be infinite.** The host can set writing time to infinite. Then the hurry-up timer is always on and its setting is locked on.
- **Hurry-up timer starts on the first Done (replaces requests 3–7 timing).** With a hurry-up timer, the first player to press Done starts the hurry-up countdown at once, however much writing time is left. Writing ends when the hurry-up countdown or the writing time runs out, whichever comes first. Without a hurry-up timer, pressing Done triggers nothing for others; writing ends when the writing time runs out.
- **Editing after Done (replaces the host setting).** The "edit after Done" host setting is removed.
  - Without a hurry-up timer, a Done player can un-tick Done and keep editing until writing ends.
  - With a hurry-up timer, the player whose Done started the countdown is locked for the rest of the round. Anyone else can un-tick Done and edit until writing ends.
  - A player cannot edit while Done is ticked.
  - If every round participant is Done, writing ends at once.
- **Settings save themselves.** Changes in game settings apply without a Save button, at the latest when the host starts the match.
- **Kick during a match.** The host can kick a player at any phase, including writing, review and standings, not only in the waiting room. The existing kick rules (ban, answers kept for the round) apply.
- **Client-first responsiveness.** This is a party game, so cheating over the network is not a concern. A player's own actions (votes, Done, Ready, review Done, answer edits, chat and so on) show on their screen at once, then go to the host. The host stays the source of truth for shared state and may correct the client if it disagrees; the client must not wait for the host before showing its own action.

## B. Text input

- Text fields save as you type; no Enter is needed.
- Backspace deletes one character. Neither Backspace nor the phone's Back button clears the whole field.
- Text fields show a visible caret.
- Scrolling a list must not open a text field. A text field opens only on a deliberate tap.
- When the keyboard opens, the focused text field moves up so it stays visible (for example the chat box).

## C. Screens and layout

- **Main menu.** One Join button. It opens the public room list, which also has a field to join by code.
- **Room list** refreshes by itself when the screen opens.
- **Hosting.** Game settings are chosen on the host screen, before the room is created, and can still be changed in the waiting room.
- **Game settings UI.** No text fields for numbers or on/off values: use sliders or steppers for numbers (with an "infinite" stop for writing time) and toggles for on/off. Categories are chips: each has an × to remove it, and a + chip adds one.
- **Writing screen.** Each category's answers are chips like the settings categories (add with +, remove with ×), not one text field with newline-separated lines. The current letter and the timer stay visible at the top while scrolling.
- **Timers** everywhere are shown with a clock symbol, not timer text.
- **Bottom navigation bar** is thinner.
- **Fonts.** Buttons use the heading font, everywhere.
- **Background.** One game-wide background/container frames every screen, so no screen shows the bare camera background.
- **Overall polish** of UI and feel, in the spirit of polished mobile party games.

## D. Feedback, animation and audio

- **Hurry-up start:** a prominent clock animation tells everyone the hurry-up timer has started.
- **Final standings:** first, second and third stand on podiums with animation and fireworks; everyone else follows in a list.
- **Audio** (files in `Assets/Audio`: `beep`, `alarm`):
  - `beep` every second while a writing or hurry-up timer has 10 seconds or less left;
  - `beep` for each letter shown during the letter draw, with the pitch lowering as the draw slows;
  - `alarm` when time runs out.
