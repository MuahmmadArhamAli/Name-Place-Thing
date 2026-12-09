# Request 06: tick-tick trigger and player editing

- Writing Done is a boolean. A player may unmark it before normal-time expiry; if no participant remains Done when normal time expires, tick-tick does not start then.
- If at least one round participant remains Done at normal-time expiry, tick-tick starts at that moment. If none does, a later Done starts it.
- A player still marked Done at normal-time expiry cannot edit. Other players may edit during tick-tick while their Done flag is unmarked. Whether the host edit-after-Done setting prevents unmarking or only prevents further edits needs confirmation.
- Still open: whether unmarking is possible when that host setting is off, and whether a started countdown can be canceled if all Done flags become false.
