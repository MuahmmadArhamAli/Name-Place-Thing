# Request 01: clarified rules and milestones

The user confirmed these requirements after the initial draft. They supersede fixed categories, three-answer cap, 3/5-round options, fixed writing/review times, and end-on-host-loss behavior.

- Target PC and mobile eventually; mobile first.
- Public and private rooms. All players Ready before start. Host may kick any player at any time.
- Unlimited answers per category. Host setting controls editing after Submit.
- Random letters from all 26 English letters without replacement; up to 26 rounds.
- Players vote on invalid answers; majority rejects. Configurable review timer. If all players mark Done, advance without reopening.
- Retain prototype scoring: at most one selected answer per player per category, 10 unique, 5 shared, 0 absent; maximize group total.
- Late joiner plays from next round. New host must take over if host disconnects.
- Chat and round history are essential in the first playable game.
- Minimum writing period. A finished player can then start shared “tick tick 1, tick tick 2 …” countdown. Host settings include round, review, and tick-tick timers.
- Basic categories: Name, Place, Thing, Animal, Food, Entertainment. Host may remove any, must retain at least three, and may add custom categories.
- Organize the implementation plan into milestones. Art and audio come after game systems.

Unresolved details are tracked in `implementation.md`. Validation must cover flexible categories and answers, deadlines, review consensus, late joining, and host migration.
