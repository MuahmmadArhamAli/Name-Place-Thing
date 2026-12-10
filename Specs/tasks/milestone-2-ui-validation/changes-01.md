# Review correction 01: preserve category identities

`Assets/Game/UI/Core/BootstrapUiSystem.cs` must send the accepted category `Id` back with edits. Do not invent an index-based ID on each Apply; that causes the server to replace existing category identities after ordinary setting changes. Keep each row tied to its accepted ID through rename and reorder, assign a new/empty ID only for new rows, and verify an unchanged category retains its ID after Apply and reorder.
