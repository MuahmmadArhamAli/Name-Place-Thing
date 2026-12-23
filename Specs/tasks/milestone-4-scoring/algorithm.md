# Exact category scoring algorithm

For every valid nonempty locked line, trim outer whitespace and group with ordinal case-insensitive comparison. Distinct internal spacing remains distinct. Each original participant may connect to each normalized answer once. Lines from nonparticipants and invalid lines are ignored.

Scoring rule: a unique answer scores 10, a shared answer 5 for each of its players, and no answer 0. The optimizer maximizes the group total and supports at most 20 original participants.

Tie order: sort original stable identity strings by ordinal comparison. Sort normalized answer strings by ordinal case-insensitive comparison, then ordinal comparison as a total-order fallback. Among maximum-point outcomes in which every participant with at least one eligible answer has a selection (such an outcome always attains the maximum), choose the one whose vector of selected answer ranks, compared first player first, is lexicographically smallest. Published rows follow ordinal stable identity order for category awards; round and final standings follow descending total points then ordinal stable identity. Equal totals retain equal rank.

## Algorithm

1. Compression. Group answers by the exact set of participants who gave them. In each group keep only the first answers in sort order, as many as there are participants in the set.
2. Maximum total. Giving a participant with an eligible answer one of their answers never lowers the total, so the total is 5 times the number of such participants plus 5 times the number of answers held by exactly one participant. Find a maximum participant-answer matching and the deficient core: the participants reachable from unmatched participants by alternating paths, and their answers. Participants outside the core keep their matched answer. In each connected core component, search breadth-first for a smallest set F of shared answers such that every participant with no answer in F can be matched into the remaining answers. When a set fails, only the answers reached by the failed alternating search are tried next.
3. Tie order. Solve once and record the number of uniquely held answers. Then take participants in order. For each, try their answers that sort before the current selection, lowest first, restricting the participant to that answer and solving again. Keep the first one that reaches the same unique count, and fix the participant to the final choice before moving on.

## Correctness

Compression: answers with the same participant set are interchangeable. Replacing a used answer by an unused lower one from the same group changes no counts and makes the vector smaller, so the smallest optimum uses only a prefix of each group, no longer than the set size.

Maximum total: outside the core every participant holds a unique answer, and no assignment can do better than those participants plus the best core result. In a component, each answer outside F keeps exactly one participant: the matching starts as the core matching restricted to those answers, which covers all of them, and each alternating-path flip keeps them covered. Feasibility of F is upward closed. When F fails, the failed search has fewer reachable answers than participants, none of them in F, so every feasible superset of F must add one of those answers. Breadth-first order therefore reaches a smallest feasible F first. The general problem is NP-hard, so the search is exponential in the core size, which the 20-participant limit bounds.

Tie order: the solver is exact under restrictions, and the current best selection is always a maximum consistent with every participant already fixed. Each participant therefore receives the smallest answer that any such maximum allows.

## Verification and timing

A source-linked .NET 10 Release harness outside Unity compared the full award vector (identity, selected answer, points) with an independent exhaustive reference on 20,000 random cases with 1 to 6 participants, 400 with 6 to 8, and a few fixed cases, with no mismatches. A second harness compared the selected answers with its own exhaustive reference on 48,600 cases, also with no mismatches.

Timings are for 20 participants, after a warm-up, and include input construction, normalization, optimization and result generation. They are .NET 10 Release measurements on one machine; Unity Mono was not measured. Live multiplayer timing remains unverified.

| Case | Median | Maximum |
| --- | --- | --- |
| Complete overlap, 20 answers each (400 lines) | 0.65 ms | 2.3 ms |
| Complete overlap, 200 answers each (4,000 lines) | 1.9 ms | 7.9 ms |
| Complete overlap, 2,000 answers each (40,000 lines) | 29 ms | 45 ms |
| 500 unique answers each (10,000 lines) | 7.7 ms | 28 ms |
| Random pools of 5 to 2,000 answers, nine mixes of 300 cases | at most 0.59 ms | 1.6 ms |
| 30,000 random cases over 3 to 19 answers with copied answer lists | 0.14 ms | 11 ms |

## Match publication contract

Bootstrap consumes only `OnCategoryReviewLocked` and passes its final locked result plus Match's frozen original identity list to `ScoringSystem`. It passes the immutable award to `MatchSystem.PublishCategoryScore`, which adds only that completed category to the public snapshot. On the final review lock, Match calls `OnReviewComplete`; Bootstrap sends server-derived standings to `MarkRoundResultPublished`. Match changes to `RoundScoreboard` with a 15-second server-time deadline, or to persistent `FinalStandings` when the configured round count is reached. Its server `Update` alone begins the next round after the deadline. Completed category summaries and the deadline are cleared on that transition; cumulative scores remain in the server-owned scorer. No client command advances the round.

Authenticated service identities stay in the scorer and Match's server-only mapping. At round start, Match gives each identity a match-local `scorer-N` presentation key and stores the roster's safe display label, so a departed scorer keeps their label. Public award and standing DTOs contain only `PlayerKey`, `DisplayName`, points, and selected answer. Unity's `JsonUtility.ToJson` serialized a populated `LobbySnapshot` with those fields and no `Identity` field. The main Unity Editor completed script compilation with zero error Console entries after the correction. This is a serialization and compile check, not live multiplayer validation.

The completed-category DTO also carries every locked line's opaque answer ID, safe presentation key/label, text, and final validity. Its factory receives only that category's locked result, so no future-category answer enters the snapshot. A source-linked check covered rejected and unselected valid lines, and a Unity `JsonUtility` execution serialized the same case without service identities or future-category text. The main Editor compiled the corrected code with zero error Console entries.
