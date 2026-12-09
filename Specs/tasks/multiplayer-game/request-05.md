# Request 05: editing, whitespace, and review lock

- With editing after Writing Done disabled, pressing Done freezes the player's text. With editing enabled, the player must unmark Done before editing. This revises the earlier statement that Writing Done could never be undone.
- Leading and trailing spaces are trimmed before validating or comparing answers. Internal spaces are preserved. Thus `  A B C      ` is treated as `A B C`, while `Apple Pie` and `Apple  Pie` are distinct. Case differences and repeated normalized lines are ignored.
- The final Review Done immediately locks the category and advances. Until then, invalid-answer votes and Review Done can be changed; answers cannot be changed during review.

Remaining timing question: how an early Writing Done affects tick-tick at normal-time expiry and whether unmarking after tick-tick starts affects the countdown.
