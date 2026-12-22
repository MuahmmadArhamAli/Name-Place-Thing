# Milestone 8: art and motion pass

Status: art follow-up, DOTween motion, and [Android APK](../milestone-8-android-apk/implementation.md) are complete and lead reviewed. See [milestone review](review.md). Audio and music controls remain deferred because source audio is not available.

## Tasks and order

1. [Apply supplied Toy Box art to the live portrait uGUI flow](../milestone-8-art-ui/implementation.md). Reuse the existing Shared and Letters sprites, with ReferenceScreens as compositions. Keep functional controls and dynamic content live.
2. [Add short DOTween motion tied to visible gameplay state](../milestone-8-motion/implementation.md). Run after the visual structure is settled so scene and builder edits do not conflict.

Both tasks follow the delegated implementation workflow and Unity coding conventions. The existing dirty scene and UI builder contain previous milestone work and must be preserved. Keep BootstrapUiSystem as the view owner, use its presentation input, and leave authoritative networking and rules alone. Mocks may exercise visual states without a multiplayer session. Do not use desktop control or make a player build.

## Review and validation

Review each actual diff against its task spec. Check asset import and slicing, scene references, control accessibility, motion lifecycle, and preservation of gameplay. Use Unity MCP for a light portrait Editor check and, only if a visual change touches network state, a short multiplayer peer check. Record observed versus mocked behavior and any unavailable checks. No heavy regression run.
