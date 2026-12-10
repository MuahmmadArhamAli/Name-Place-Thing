# Milestone 2 UI and multiplayer validation

Status: agent-observed checks partially passed on 2026-12-10. Authenticated Kick/removal/ban passed the live follow-up below. The user separately confirmed testing the other remaining behavior and accepted the unrun service-removal failure/retry and delayed-room check as an exception; Milestone 2 is complete for now under [milestone Request 01](../milestone-2/request-01.md). No player build or desktop control was used by the agent.

## Environment and method

Unity 6000.0.68f1; Multiplayer Play Mode 1.2.1; NGO 2.14.0; Multiplayer Services 2.5.1; uGUI 2.0.0. Saved scene `Assets/Game/Scenes/Bootstrap.unity`.

MCP routing used main `Name_Place_Thing@11a46f3c641e454e` and MPPM Player 2 `mppm02b68f35@5a1eba323d54e7c6`. Main Authentication profile was `default`, clone `mppm-959ad2e3e7fc3570`. Player2 had tag `Player2`. Installed MPPM PlayerTwo.Activate returned true/None; clone reached Launched. A temporary Editor-only clone-guarded MCP bridge initializer connected its existing bridge. This initializer is removed after the run.

All ordinary actions invoked the actual serialized Button.onClick or input/toggle controls through MCP execute_code. Direct rejection checks called BootstrapSystem intents, the same handler boundary used by the UI. Observations read live UI Text, button interactivity, and the view's last owner-provided BootstrapPresentation. No server state or display snapshot was injected to claim network success.

## Scene and compile

- Unity refresh/compile passed with zero Console errors before testing.
- Upgrade Bootstrap Room UI replaced only existing Canvas children. Preserved root objects BootstrapSystem, NetworkManager, EventSystem, existing root dependencies and scene NetworkObject identity. One Canvas; all serialized UI object references assigned.
- Entry and room content use vertical scroll areas. Status is outside both panels and remained active while connected and during the actual Kick error.

## Public room, settings, Ready and Start

- Main actual Host Public created `M2 MCP Public`, cap 2, code `HRDN6N`. UI showed Host/Public/1 of 2/Waiting. Creating progress showed Connecting.
- Player2 actual Refresh discovered a row `M2 MCP Public | 1/2 | Waiting`. Clicking its row joined through JoinRoom. Both eventually showed Connected, 2/2, Waiting; NGO IDs host 0 and client 1.
- Host Rounds=27 Apply produced visible `Rounds must be 1–26.` Host Rounds=5, tick-tick=true and an added `Sport | Games | Cricket` category propagated to Player2 with the same category IDs, values and details. Player2 settings inputs were non-interactable.
- Player2 direct StartMatch and UpdateSettings intents were rejected with visible `Only the host can do that.` Phase stayed Waiting.
- Player2 Ready alone left host CanStart=false and Start non-interactable. Accepted host category reorder preserved every existing ID (comparison returned true), and reset both Ready flags to false.
- Both actual Ready buttons resulted in CanStart=true and host Start enabled. Actual host Start produced Ongoing/currentRound=1 on both, UI `Ongoing — Round 1 (observation only)`, Start disabled. No writing countdown was fabricated.
- Player2 Leave cleared its visible code input, roster and settings, and returned Entry; host became 1/2 while retaining Ongoing/Round1. Player2 Refresh showed `M2 MCP Public | 1/2 | Ongoing — Round 1`. Clicking that row late-joined successfully, both showing Ongoing/currentRound=1 (client now NGO ID 2). This proves marker-only observation, not later writing spectator restrictions.
- Main host Leave produced Player2 visible Disconnected/host lost and cleared room display. The original hidden-Leave recovery gap was found and corrected with an Entry return/clear button; post-correction evidence is recorded below.

## Private room and errors

- Creation cap 21 was rejected visibly as `Room capacity must be 2–20.`
- Main actual Host Private created `M2 MCP Private`, cap2, code `6NFCPK`. Player2 Refresh returned an empty public room list while this private room existed; UI presented the no-public-rooms empty state.
- Player2 Join code `INVALID` produced visible `Connection failed: session code 'INVALID' contains an invalid character 'I' (U+0049) at index 0`; Host retry remained interactable.
- Retrying Join with `6NFCPK` connected both to Private/2 of 2/Waiting (host 0, client 3), matching default settings and six basic categories. Host Leave in Waiting was exercised before stopping for corrections.

## Known failures and unrun cases

- Actual host Kick roster row in Waiting and Ongoing returned `Kick is unavailable: this connection cannot yet be verified against an authenticated room member.` Status stayed visible. No removal occurred. Kicked-client reason, same-identity ban, rejoin rejection and kick race therefore fail the acceptance gate and are unverified; they must not be reported as passed.
- Full-room admission rejection is unrun: two connected instances filled the 2-player room, but there was no third independent identity attempting admission. The display cap and creation boundary were verified only.
- Publication-failure retry, abrupt participant transport loss, Android layout/input, mouse/keyboard interaction, and simultaneous visual inspection were not run. Voluntary participant Leave, rejoin and host Leave were observed. Host migration remains a later milestone.
- Text-area category editing preserves names/IDs on ordinary rename and separate reorder. A combined rename plus reorder in a single Apply is ambiguous and may create a new ID; use separate Apply actions for those operations.
- The initial run exposed stale settings validation text after a successful edit; root correction02 addresses this with explicit acceptance feedback. Post-correction result is recorded below.

## Console

Both main and clone Console error queries returned zero error entries during the connected public/private run. The main warning query during the public run also returned zero. Final post-correction compilation/console and temporary helper removal are recorded below.

## Review corrections and final cleanup

- Correction01: accepted IDs survived actual category reorder (all matched original IDs). A later actual rename Name→Person retained ID `415927d40da54dc283647f73e409c0fd`. Removing categories down to three replicated to Player2; attempting two showed `Use 3–20 categories.` and a valid Apply then showed `Lobby settings updated.`
- Correction02: actual host UI Rounds27 Apply showed `Connected: Rounds must be 1–26.`; subsequent valid Rounds4 Apply showed `Connected: Lobby settings updated.` Separate simulated child feedback callbacks (not network evidence) verified validation acceptance clears only its own error and preserves a later kick error and later publication error.
- Correction03: final saved scene contains Entry Return/Clear wired to the existing Leave handler. After real host Leave in Waiting, Player2 showed Disconnected with Return visible; invoking its actual Return button produced Entry, empty owner join code and input, zero roster, and Return hidden. The first correction rerun had one clone NullReference because the virtual Editor retained its previously loaded scene with the new reference missing. Stopping and explicitly reopening the saved Bootstrap scene in that clone assigned the reference; the clean connected rerun and final error checks passed.
- Captured through Unity ScreenCapture and visually inspected `Temp/milestone-2-room-ui.png` and `Temp/milestone-2-settings-ui.png` at 1920×1080. Room controls and scrolled categories/Apply were readable without overlap; Status stayed above the scroll area. This is Unity render inspection, not native desktop automation or physical input testing.
- Attempted MPPM Player3 for full-room admission: Activate returned true/None, clone `mppma5518436` remained Launching at Initial Refresh, never appeared as an MCP instance during the monitored interval. Full-room rejection remains unrun. Deactivated only this newly created Player3 through MPPM: true/None, final state NotLaunched. Existing Player2 was left enabled.
- Removed temporary clone bridge script and its .meta. No persistent validation hook or player build remains. Returned main and Player2 to Entry and stopped Play mode.
- Final Unity refresh/compile completed. Main reported playing=false, compiling=false, scriptCompilationFailed=false, sceneDirty=false, one Canvas, and no missing serialized UI object references. Main Console error query returned zero entries. Player2 final state/error query is recorded after this paragraph if available.
- `git diff --check` passed (line-ending warnings only). Existing script/scene .meta GUIDs were preserved. No Bootstrap/Match/Session implementation was edited by the UI agent.
- Player2 final query: playing=false, compiling=false, scriptCompilationFailed=false; Console errors=0.

## Authenticated Kick follow-up: initial live run (2026-12-10)

This section supersedes the earlier unavailable-Kick observations for the normal successful service-removal path. Service-removal-failure retry correction and final retest remain pending.

Used the same main and Player2 MCP identities. Main Authentication `default` / service identity `CVGWLitPLyg0zOxE0GM0UsV5UUaG`; original Player2 `mppm-959ad2e3e7fc3570` / `jv1CEuRt5vmu4PErhFiPSwvtSBWf`.

- Main compiled identity implementation cleanly. Player2 initially used stale cached compiler input for previously removed `TemporaryCloneBridge.cs`, causing CS2001 after a long rebuild. Attempting refresh directly in the read-only MPPM clone emitted read-only AssetDatabase/import errors; these are Editor validation setup failures. Graceful MPPM deactivate/reactivate and main compilation with the original clone-only bridge class restored synchronization/routing. Before tests, clone reported compiling=false, scriptCompilationFailed=false and the new BeginIdentityVerification method present. No native desktop control or player build was used. Temporary bridge remains until final correction retest, as coordinated with the lead.
- Actual main Host Public created `Kick Waiting Validation`, cap2, code `FG9KJQ`. Player2 clicked its refreshed public row. Both eventually showed Waiting and roster NGO0/1; host Session.TryGetVerifiedIdentity(1) returned true with Player2's authenticated service identity. This observed admission used the live Sessions proof write/refresh/challenge flow, not injected state.
- Focused nonmutating checks on the actual host Session: duplicate admitted NGO1/identity, empty identity and host-identity claim each returned false from VerifyIdentityAsync; Match.IsIdentityChallengeCurrent(1, stale nonce) returned false. These validate rejection guards, not a simulated successful network proof.
- Player2 direct Bootstrap.Kick(0) (same intent boundary as UI) was rejected with visible `Only the host can do that.` Both players remained in roster.
- Actual host roster Kick button in Waiting: Player2 first showed `Connected: You were removed by the host and cannot rejoin this room.`, then `Disconnected: You were removed by the host and cannot rejoin this room.` Host roster became sole NGO0; host service member query for target=false and ban query=true.
- Player2 clicked Return then retried the same room by code. It was disconnected with `Room identity could not be verified, or this identity is banned. Please leave and join again.` Its active roster stayed empty; host stayed one member. Return/Refresh/public-row rejoin with the same authenticated identity was likewise rejected before Match admission.
- After Return, changed Player2 to a distinct real anonymous Authentication profile `mppm-kick-healthy-20261210`, identity `5iCttQw2j2wJS9XPs4QiIzyDKDtg`, and signed in through the installed Authentication API. The actual Join Code UI admitted it to the same room as NGO4. Host reported verified mapping=true, membership=true and ban=false, demonstrating the first identity's ban did not affect the second.
- Healthy identity actual Leave/Join Code succeeded voluntarily, returning as NGO5; host ban query remained false. Both Ready buttons then enabled actual host Start; both observed Ongoing/currentRound1.
- Actual host Ongoing roster Kick: target saw the same clear reason and then Disconnected with empty roster. Host retained Ongoing/Round1 with one member. Host service member=false and ban=true for this second target. Same-identity code retry was rejected before Match admission with the banned/unverified reason.
- Cleared target's final retry through actual Return, restored original Player2 Auth profile, left/deleted main's test room, and stopped main Play mode (which also stopped Player2). No user scene edits were made. Temporary bridge retained for the coordinated final correction retest.
- Console: main query returned zero errors. Player2 had one Unity Services Wire websocket error during the repeated removal/rejoin run: `The header part of a frame could not be read.` Network observations above still completed. This is recorded rather than claiming a zero-error final run; stack/final retest should determine whether it repeats. Setup CS2001/read-only/DockArea transients are described above.

## Kick retry correction: final validation and cleanup (2026-12-10)

- Main Unity MCP refresh/requested compilation after changes-03 completed with playing=false, compiling=false, scriptCompilationFailed=false, sceneDirty=false; Console errors=0. Player2 was stopped and reported compiling=false and scriptCompilationFailed=false.
- Player2 final Console contained two retained Services Wire websocket errors, timestamped 12:37:40 and 12:39:57: `The header part of a frame could not be read.` No additional live service run was performed in this final check, so recurrence and impact remain unresolved. The clone initially reported sceneDirty=true. Reopening its existing saved Bootstrap scene through Unity MCP, without saving, discarded that transient state and returned sceneDirty=false. Main scene stayed clean throughout.
- Reviewed Session.RemovePlayerAsync/RetryPendingRemovalAsync and Bootstrap.OnKickRequested. The pending identity and ban are retained on failure, retry loop is bounded to two delayed retries (1s, then 2s), and each delayed call checks captured Session reference, room generation, disposal, pending identity and server state. ReleaseSessionAsync advances generation and clears pending removals. Bootstrap checks generation before post-await disconnect/feedback. These are source observations, not runtime retry evidence.
- **Unrun:** focused initial service-removal failure, retry success, terminal third-attempt failure feedback, and delayed retry across room replacement. There is no injectable service-removal seam. Safely forcing those cases would require an isolated service/network test adapter or production mutation; neither was added. Static guard review does not satisfy this runtime acceptance gate. No real service removal was invoked by this final check.
- Removed `Assets/Game/UI/Editor/TemporaryCloneBridge.cs` and its .meta. The first compilation request after filesystem removal used stale AssetDatabase compiler input and emitted CS2001 for the deleted helper. A main-only `AssetDatabase.Refresh(ForceUpdate)` rebuilt that input; final main query returned compiling=false, scriptCompilationFailed=false, sceneDirty=false and Console errors=0. This setup transient was resolved rather than leaving the helper behind. No clone AssetDatabase refresh was attempted.
- Player2 last successful query after helper removal (before the main refresh) reported playing=false, compiling=false, scriptCompilationFailed=false, sceneDirty=false and the same two retained Wire errors. Main and clone were left stopped. No gameplay or saved scene edits, desktop control, player build, or persistent validation hook were introduced. `git diff --check` passed with line-ending warnings only.

## Kick retry: safe absent-member service probe (2026-12-10)

- Main started clean and stopped. Through Unity MCP only, entered Play mode and hosted disposable private `Retry Safe Probe`, cap2. Before removal, host=true, exactly one NGO connection, and random synthetic service identity `NPTProbee60cb8a5ffcc406593c3` was absent from Sessions and unequal to the host identity.
- Direct Session.RemovePlayerAsync(fake) completed with result=true, banned=true, member=false, pending=false. Bootstrap message remained `Connected.` The service path treats this absent-member removal as success. This is a real service call against a nonexistent member, not failure/retry evidence. No real player, verified mapping, or targeted Kick RPC was affected.
- Stopped probing after unexpected success. Initial removal failure, bounded retries, terminal failure feedback and delayed retry across replacement remain **unrun**. No additional MPPM/full-room attempt was made.
- LeaveAsync completed; room name empty, NGO listening=false, generation advanced 1→2. Stopped Play mode. Main final playing=false, compiling=false, scriptCompilationFailed=false, sceneDirty=false. No compilation was requested because no source changed. Console returned one Services Wire error timestamped 15:25:40: `The header part of a frame could not be read.` No saved scene edit, desktop control, player build or persistent test helper was introduced.
