using System;
using System.Diagnostics;
using System.Globalization;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace NamePlaceThing.Session
{
    internal sealed class ConnectionAttempt
    {
        private readonly string _id = Guid.NewGuid().ToString("N");
        private readonly string _operation;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Object _context;
        private string _outcome;

        internal ConnectionAttempt(string operation, Object context, bool isRecovery = false)
        {
            _operation = operation;
            _context = context;
            IsRecovery = isRecovery;
        }

        internal bool IsFinished { get; private set; }
        internal bool Failed => IsFinished && _outcome != "connected";
        internal bool IsHost => _operation == "host";
        internal bool IsRecovery { get; }
        internal bool NgoConnected { get; private set; }
        internal double? LobbyStartedAt { get; set; }
        internal double? IdentityStartedAt { get; set; }
        internal bool SnapshotReceived { get; set; }
        internal bool CleanupRecorded { get; set; }
        internal double ElapsedMs => _clock.Elapsed.TotalMilliseconds;

        #region Timing and outcome
        // Stage, event and detail must be project labels or safe codes. Never pass service messages or payloads.
        internal void Record(string stage, string status, double? startedAt = null, string detail = null)
        {
            var elapsed = ElapsedMs;
            var duration = startedAt.HasValue ? FormattableString.Invariant($" durationMs={elapsed - startedAt.Value:F3}") : "";
            Debug.Log(FormattableString.Invariant(
                $"ConnectionDiagnostics utc={DateTime.UtcNow:HH:mm:ss.fff} attempt={_id} operation={_operation} stage={stage} event={status} elapsedMs={elapsed:F3}{duration}{detail}"), _context);
        }

        internal void RecordNgoConnected(string source)
        {
            if (NgoConnected) return;
            NgoConnected = true;
            Record("ngo_connection", "connected", detail: " source=" + source);
        }

        internal void SetOutcome(string outcome)
        {
            _outcome ??= outcome;
        }

        internal void Finish(string fallbackOutcome)
        {
            if (IsFinished) return;
            SetOutcome(fallbackOutcome);
            IsFinished = true;
            Record("attempt", _outcome, 0);
        }

        internal static string ExceptionDetail(Exception exception)
        {
            var detail = " errorType=" + exception.GetType().Name;
            if (exception is Unity.Services.Core.RequestFailedException request)
                detail += " errorCode=" + request.ErrorCode.ToString(CultureInfo.InvariantCulture);
            if (exception is Unity.Services.Multiplayer.SessionException session)
            {
                detail += " sessionError=" + session.Error;
                // Unknown hides the service's reason (a full room, a Lobby events failure), so keep its text.
                if (session.Error == Unity.Services.Multiplayer.SessionError.Unknown && !string.IsNullOrEmpty(session.Message))
                {
                    var message = session.Message.Replace(' ', '_');
                    detail += " message=" + (message.Length > 120 ? message.Substring(0, 120) : message);
                }
            }
            return detail;
        }
        #endregion
    }
}
