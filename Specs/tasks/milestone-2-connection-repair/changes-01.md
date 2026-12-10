# Correction 01: connection lifetime ownership

Status: required during review.

In `SessionSystem.ConnectAsync`, own the cancellation source in a local variable and dispose that instance in `finally`; avoid dereferencing a mutable field for disposal. Guard post-await success/error publication against disposal and a superseding room generation. The 45-second bound must also cover service initialization or the UI can stay Connecting indefinitely before the Sessions call. Ensure cancellation and cleanup lead to one usable entry state without a late callback overwriting it. Check the lobby-admission timeout path for the same race. Validate via focused source/Unity compile and, if possible, a normal host/join/leave run.
