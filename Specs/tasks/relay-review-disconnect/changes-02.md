# Correction 02 — recover actual ProtocolTimeout disconnects

Live two-editor ordinary late join passed identity proof and admission during Review, but the client then received a real Unity Transport `ProtocolTimeout` disconnect before FinalStandings. NGO did not emit `OnTransportFailure`; the client fell to Disconnected while the host reached FinalStandings. The current recovery patch only retries after `OnTransportFailure`, so it misses this observed transport failure.

Required change: classify an unexpected client transport disconnect with a transport timeout reason as recovery eligible when it is not an intentional Leave, kick/ban, host loss, or already attempted recovery. Keep one bounded fresh Relay attempt, full identity readmission, and failure guidance. Do not broaden to arbitrary NGO disconnects without evidence. Verify with the observed ProtocolTimeout path or a RelayLayer failure, plus final standings agreement.
