# Scoring correction 01: public result labels

The current in-progress public award and standing snapshots expose `Identity`, which is the authenticated service identity used internally for scoring. Existing Match and Review public snapshots keep that value private.

Keep stable identities in `ScoringSystem`, `CategoryScoreResult`, and server-only result data. Before publishing `LobbySnapshot.CompletedCategories` or `LobbySnapshot.Standings`, map each identity to a safe display label and stable public presentation key. Retain a readable label for a departed scorer. The UI must not serialize or display service identity. Verify this with a focused snapshot serialization check, and keep deterministic score/rank order and once-only awards unchanged.
