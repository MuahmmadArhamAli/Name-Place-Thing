# Review correction 01: readable room-name validation

`Assets/Game/Session/Core/SessionSystem.cs` contains a replacement character in the room-name validation message. Use a readable ASCII range (`1-40`) and verify the displayed text remains legible after Unity import. Recheck host leave/delete behavior against installed Sessions APIs during compilation.
