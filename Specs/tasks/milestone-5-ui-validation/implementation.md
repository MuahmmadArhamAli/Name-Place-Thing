# Basic UI and multiplayer validation

Status — implemented and reviewed; live multiplayer validation is partial because Relay failures blocked the return and final checks. See [validation.md](validation.md) and [correction 01](changes-01.md).

Review correction: [changes-01.md](changes-01.md) covers bounded long-history rendering and safe chat reprojection after a mask change.

Extend the existing Bootstrap uGUI in `Assets/Game/UI/`, the existing Bootstrap scene, and its editor builder where needed. Keep readable gameplay and Leave controls accessible. Use compact collapsible or selectable chat/history panels on the same screen. Chat has a scrollable ordered transcript, message entry, Send, and visible errors. History lists completed rounds and opens scrollable details with relevant letter, category, answer, decision, and points. History selection does not pause or change the match. Show empty/loading/error states and return to the live view easily. Ensure frequent match updates preserve in-progress chat text and do not jump transcript/history scroll. Expose masking via the existing host settings Apply flow. Show the waiting-for-next-round state to observers while keeping timers, chat, and read-only content visible. Preserve normal writing, review and scoring controls for active players.

## Light Unity MCP check

Use independent Multiplayer Play Mode instances through Unity MCP, authenticating each independently. No desktop control or player build. Use short allowed timers and existing real lobby controls.

1. Host a room for at least three; join a second peer, set masking and two rounds, Ready both, start. Exchange chat before and during play. Confirm meaningful writing input from both and canonical scoring with masking.
2. Join a third peer while writing or review is active. Verify the displayed phase/letter/deadline, retained chat, spectator permissions, no unrevealed texts, and live chat from that peer. Move through review together and inspect visible revealed and completed data.
3. Confirm first-round history and scores. During a playable second round, have a scored player leave and rejoin with the same profile where the session allows it. Verify persistent chat attribution, prior points, current clock and observer status. Confirm the original late joiner receives active controls at the next-round handoff. Check that each present peer sees agreeing final standings and prior history.
4. Check a few rejected actions and representative mask examples. Review emitted snapshot shape and server guards independently if some invalid commands cannot be invoked through normal controls.

Record the exact setup, actions, observed result, Unity compile errors if any, and unverified cases in `validation.md` beside this spec. Classify actual transport problems according to the existing Relay issue and record whether same-room join or automatic recovery was exercised. Real play observations must be distinguished from source checks or synthetic presentations.
