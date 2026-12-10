# Review correction 01: remove empty recovery hook

`Assets/Game/Match/Core/MatchSystem.cs` adds `OnAuthoritativeStateChanged()` as an empty method called at each phase transition. This is a no-op abstraction and makes the foundation look as if it captures recovery state when it does not. Remove the method and its calls. Keep the future snapshot cadence and recovery boundary in the milestone/task documentation only. Verify the focused C# compile still passes. Do not add migration behavior in milestone 1.
