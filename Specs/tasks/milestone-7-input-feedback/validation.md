# Milestone 7 input and feedback validation

Unity 6000.0.68f1. Checks used Unity MCP against the saved Bootstrap scene and both independent Multiplayer Play Mode instances. No desktop control or player build was used.

## Live Multiplayer Play Mode

- The primary Editor hosted a private room and Player 4 joined through the bound UI actions. Both showed a 2/2 roster. The host initially saw the two-player Start blocker, then the all-Ready blocker. An out-of-range Rounds value of 27 remained in the field through peer admission. The settings message gave the accepted range and directed the host to edit and apply again. A corrected setting applied and both Ready actions enabled Start.
- Both peers entered Writing. The host entered two lines and saw the affected Name category and wrong-letter line number. Calling uGUI's Editor Return event at the caret inserted a literal newline, left focus active, and kept Writing Done false. Switching to another category retained the previous field value and released its focus. The independent peer had six empty local and visible Writing fields before the host's answers were revealed.
- The corrected draft changed from Pending save to Saved. The host retained focus and selection at indices 2 and 5 across clock, routine presentation and real acknowledgement renders. An overlong 257-character line was retained, showed the line limit, and kept Writing Done false when the bound Done action was invoked. The server then locked Writing. The host had no selected field and Review showed the affected unsaved category with an explanation that Review uses the last saved versions.
- Empty Chat appeared beside the composer. A local over-limit chat send preserved its text. Four valid sends reached the transcript, and the server rate-limited the fifth and preserved it for retry. Chat actions left Writing Done false.
- A later Review category had no submitted answers and its normal Review Done remained eligible. A deliberately unknown answer ID submitted through the existing Review intent reached the authority and produced an actionable error in Review. Review Done remained available within the current category's deadline.
- Player 4 briefly lost its Relay allocation, rejoined the same room automatically and continued as NGO client 2. Its Console recorded the associated Relay allocation, transport failure and NGO shutdown errors. The primary Console had no errors and logged one pre-existing recovery storage rate limit warning. Both peers used Leave, returned to Entry, and stopped Play Mode. Final MCP routing returned to the primary.

## Controlled Editor checks

- Room list callbacks showed the initial browsing prompt, fetching, a successful empty result and a failed refresh with a previous row still displayed. Refresh remained available after the failure. Bound Entry actions showed missing join-code and missing room-name feedback.
- Injected presentation states showed waiting for scores, loading history, empty round history, loading round detail and unavailable round detail with a visible Back action. The existing publication callback made the visible retry appear in the shared header on failure and disappear on success.
- A controlled uGUI cancellation flag followed by the actual deselection path preserved a multiline edit and cleared focus. This exercised uGUI's cancellation handling in the Editor.
- A controlled delayed chat rejection kept newer typing in the composer and showed the rejected older message alongside the retry guidance.
- After the final compilation, a controlled DraftSystem acknowledgement rejection exposed Retry, preserved the text and kept Done unrequested. Retry returned to Pending save, and a matching successful acknowledgement produced Saved. Final scene inspection found 83 view object references excluding the script, zero missing, zero primary Console errors, an unlimited MultiLineNewline Writing template, and the existing Retry and Apply controls alongside their feedback.
- Controlled fixtures were executed as MCP snippets, and the view was restored to its real Bootstrap presentation afterward.

## Pending

- Native Android Return, keyboard back/dismissal, caret visibility with the native keyboard open and IME composition require an authorized device run. They remain unverified.
- The final Writing-to-scores cross-client pass and network recovery acceptance belong to the separate Milestone 7 network validation task.
