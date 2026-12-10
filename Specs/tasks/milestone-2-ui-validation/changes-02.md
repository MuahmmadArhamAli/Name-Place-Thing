# Review correction 02: clear stale validation feedback

After a rejected settings edit, a later accepted edit leaves the old error in the shared status line. Clear or replace the stale error when the authoritative accepted settings snapshot arrives, without hiding a new service or kick error. Verify the UI shows the accepted state without the earlier validation error.

Scope clarification: Bootstrap cannot safely distinguish settings rejection from unrelated Match errors from message text. This correction also adds explicit OnSettingsRejected/OnSettingsAccepted callbacks to IMatchHandler and the MatchSystem settings command path. Acceptance is reported after the authoritative snapshot is published. Bootstrap tracks only settings-validation feedback and discards that marker when a service, publication, or other Match message replaces it.
