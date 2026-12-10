# Review correction 01: joined-room visibility

`Assets/Game/Bootstrap/Core/BootstrapSystem.cs` currently sets `_isPrivate` only during Host. After joining an existing private room, derive visibility and capacity from the accepted Session state before rendering. Verify a private join displays Private and the service cap, while a public join displays Public. Do not infer visibility from the join method alone.
