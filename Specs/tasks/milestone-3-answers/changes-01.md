# Correction 01: successful draft acknowledgement

Live two-instance Unity MCP validation found that a valid draft remains with an empty status and never reaches Saved. `MatchSystem` sends `DraftAcknowledgement` through `JsonUtility`; a null success `Error` arrives as an empty string. `DraftSystem.Acknowledge` treats every non-null `Error` as rejection, sets an empty error, and prevents later saves and Writing Done.

Treat null and empty acknowledgement errors as success, while retaining nonempty rejection messages. Keep version, round, lock and chunk ordering guards intact. Add a focused test that reproduces the empty-string success acknowledgement, including Done flush after acknowledgement. Re-run the answer checks. Then the lead must retest on independent Unity instances: valid edit reaches Saved, Done follows acknowledgement, and invalid text remains visibly rejected. Do not change MCP/tooling code.
