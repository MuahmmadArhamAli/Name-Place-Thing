# Review correction 03: disconnected entry recovery

The disconnected state displays entry controls while its status tells the player to Leave, but the Leave button is hidden with the room panel. Add one visible return/clear action in the entry state, using the existing handler Leave path. Verify host loss or disconnection leaves a usable entry screen and the action clears stale room state and code.
