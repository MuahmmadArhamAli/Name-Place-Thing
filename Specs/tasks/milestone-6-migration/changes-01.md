# Review correction 01: former-host transfer receipt

Status: implemented; primary Editor compile and compiled-method ordering inspection passed. One live same-room transfer reached epoch 2 on the successor and Entry on the departing host. The replay remained in Waiting after a peer transport loss; it does not prove Writing/Review continuation.

`BootstrapSystem.OnMatchChanged` can update `_lastAuthorityEpoch` from the restored epoch-2 snapshot before `OnTransferReceipt` runs. The current receipt condition compares against that mutable field and may fail to release the former host even after the successor restored authority.

Capture the pre-transfer authority epoch when the host begins voluntary Leave. Accept a transfer receipt only for a newer epoch tied to that active transfer; ignore stale or unrelated receipts. Then let the former host leave without deleting the transferred room. Keep existing proof, identity, and checkpoint checks. Verify with a focused ordering check in which the new snapshot arrives before the receipt, plus one light Unity MCP transfer replay if the service permits.
