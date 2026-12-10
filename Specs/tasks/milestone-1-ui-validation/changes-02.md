# Review correction 02: NetworkManager must be a scene root

The linked Windows player log reports `[Netcode] [NetworkManagerCheckForParent] NetworkManager is nested under BootstrapSystem. NetworkManager cannot be nested.` The bootstrap scene builder currently parents its `NetworkManager` GameObject under `BootstrapSystem`.

Update `Assets/Game/UI/Editor/BootstrapSceneBuilder.cs` so the `NetworkManager` GameObject is a root object in the scene while preserving the serialized `BootstrapSystem.NetworkManager` reference and `UnityTransport` configuration. Regenerate `Assets/Game/Scenes/Bootstrap.unity` with the same builder. Verify the scene YAML shows the manager as a root and the bootstrap reference still points to it. Rebuild a Windows player and inspect its startup log to confirm this specific NGO error is gone. Do not change Session/Match gameplay behavior. Record results in `validation.md` and link this correction from the UI task spec.
