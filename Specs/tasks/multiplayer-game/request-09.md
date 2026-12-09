# Request 09: recovery and spectator behavior

- Use a 20-second reconnect grace after confirmed disconnect for both clients and host.
- Completed-round answers and scores remain if a player is later kicked or times out. Current-round answers remain if that round is already complete. Active-round participation state is removed; the precise category/round finalization boundary still needs confirmation.
- A former host returning after migration rejoins as an ordinary player. The user asked whether their original points should return; that remains open.
- Late joiners see all public current-match state, including letter, review, and scores. During writing, they cannot see current-round answers. They can watch review but cannot answer or vote until the next round.
- The host's vulgar-word setting applies to everything: player names, chat, answers, and custom category text. Block-versus-mask behavior remains open.
