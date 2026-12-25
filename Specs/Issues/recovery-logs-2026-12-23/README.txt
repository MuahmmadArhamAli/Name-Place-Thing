Logs for Specs/Issues/qa-recovery-fixes-2026-12-23.md, captured with Application.logMessageReceivedThreaded (UTC).
MCP-bridge warnings and "Received error message from Relay: not connected" spam were not captured.
run1-measure  build fc13f7b  18:31-18:38  crash run 0 (Lobby election timing)
run2-prefix   build 17cd0f8  18:40-18:47  N2 15 s and 30 s (2a, the failed one)
run3          build dae4f27  18:50-19:05  N2 30/45/60 s, N3 transfers 1-4, N1 crash run 1 (room lost)
run4          build d88aced  19:09-19:17  N3 transfer 5, N1 crash run 2
run5          build 192718b  19:19-19:34  N3 transfer 6, N1 crash runs 3 and 4 (4: room lost)
run6-final    build b26d5d5  19:35-19:59  N1 crashes A/B/C, N3 transfers 7-8, clean 4-player match
run7-timing   build b26d5d5  2026-12-24 02:28-02:53  election timing after the dashboard change (Disconnect Host Migration Time = 10 s)
run8-fast     build 5153b3b  2026-12-24 02:57-03:10  fast-election crashes 1-3 (3 players; Cid's editor was blocked by a dialog)
run9-wait170  build 1209f1a  2026-12-24 03:13-03:17  one host crash with the 170 s wait restored
