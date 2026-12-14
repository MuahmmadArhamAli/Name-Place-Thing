# Completed-round history

Status — implemented and source-reviewed. The host opened scored history in live play; large detail rendering passed a focused Canvas check, while remote large-record transfer remains unverified. See [validation](../milestone-5-ui-validation/validation.md).

Add a room-owned history system under `Assets/Game/History/Core/`. Record each fully scored round exactly once at successful `MatchSystem.MarkRoundResultPublished` publication, before the next phase can clear current results or clients can receive final standings. Keep all completed rounds through final standings while the room lives. Clear at room teardown.

For each round retain the round number and letter, category labels/IDs in match order, the fixed answer validity decisions, selected answers and category points, and the published round and cumulative points/ranks. Use the existing completed-category and standings contracts where practical. Deep-copy the completed result or use immutable data so subsequent scores, disconnects, or phase changes cannot change a prior record. Keep departed players' result rows. History holds completed rounds only. The live phase can still show completed categories of an unfinished round through its existing view.

Initial state and updates include a small ordered history index and current aggregate standings. Let verified peers request completed-round detail by round ID. Use bounded size-checked pages/chunks for detail, identified by room/round and projection revision where applicable. Preserve full records, including large valid answer lists, without sending growing history inside the regular phase payload. Request only published rounds and keep loading/error/retry local to the history view. Mask public display copies while preserving the authoritative result. Canonical drafts and service identities stay outside the history contract.

Check exactly one record per completed round, correct letter/decision/selection/points, stable earlier records after later scoring and departure, availability to a late joiner, no current-round draft or incomplete record, and usable payload subdivision for a round whose detail cannot fit one message.
