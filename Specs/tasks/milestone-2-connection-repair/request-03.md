# Request 03: player build join null reference

Status: implementation authorized by the user's follow-up.

The user reports that a built player cannot join because of an `Object reference not set to an instance of an object` exception. No player log or exact stack has been supplied yet. This supersedes any assumption that successful Editor/MPPM checks prove the standalone build path.

Find the actual null using a standalone player log or reproducible development build, including the host/join path and build-only differences. Fix its root cause within the existing Session, Match, Bootstrap, UI, scene, or player configuration ownership. Keep the existing authenticated identity proof, server authority, Relay WSS, and room lifecycle intact. Do not blanket-catch NullReferenceException or hide a broken join behind generic feedback. Make any required scene reference resilient in already built/stale scenes where feasible, and ensure the saved scene/build settings contain the corrected asset.

Validate with a fresh Windows development build and actual host/join between independent players if the environment supports it. Capture the precise stack and outcome; a successful compile or Editor run alone is insufficient. Report when the user must rebuild to receive the new code. If runtime player execution is unavailable, state that explicitly and do not claim a live build pass.
