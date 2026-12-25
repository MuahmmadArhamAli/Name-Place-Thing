using System;
using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;

static class RecoveryChecks
{
    private const string SECRET_ANSWER = "Zanzibarquest";
    private const int LIMIT = 1000000;

    public static IEnumerable<(string Name, Func<string> Run)> All()
    {
        yield return ("H2 Generate without a key returns a placeholder, never empty", NoKeyPlaceholder);
        yield return ("H2 Generate with capture disabled returns a placeholder", CaptureDisabledPlaceholder);
        yield return ("H2 Generate with unknown or too small storage limit returns a placeholder", LimitPlaceholder);
        yield return ("H2 Generate never throws when capture throws", CaptureThrows);
        yield return ("H2 placeholder is ignored by Apply and ConfirmStored", PlaceholderIgnored);
        yield return ("H2 GenerateCalls counts every call", CountsCalls);
        yield return ("H5 sealed checkpoint holds no plaintext answer", NoPlaintextAnswer);
        yield return ("H5 successor with the right key restores identical state", RightKeyRestores);
        yield return ("H5 wrong key is rejected", WrongKeyRejected);
        yield return ("H5 tampered ciphertext is rejected", TamperedCipherRejected);
        yield return ("H5 tampered header fields are rejected", TamperedHeaderRejected);
        yield return ("H5 readback receipt still confirms exact bytes only", ReceiptExactBytes);
        yield return ("H5 rotated key: old key cannot open new checkpoints", KeyRotation);
        yield return ("H5 successor lost before its first capture: next host opens with the sealing key", RotationWindow);
        yield return ("H4 same-epoch anchor within 15 s is accepted (incl. negative age)", FreshWithinLimit);
        yield return ("H4 same-epoch anchor 16 s later is rejected", StaleRejected);
        yield return ("H4 no anchor is accepted with a warning", NoAnchorWarns);
        yield return ("H4 newer-epoch anchor is rejected", NewerEpochRejected);
    }

    #region Fixtures
    private sealed class Handler : IRecoveryHandler
    {
        public string Identity = "host";
        public bool CanCapture = true;
        public bool Throws;
        public double ServerTime = 100;
        public JObject CaptureRecoveryState()
        {
            if (Throws) throw new InvalidOperationException("capture failed");
            return JObject.FromObject(new { Phase = "Writing", Answers = new { host = new[] { SECRET_ANSWER } },
                Started = "2024-01-01T00:00:00Z", Time = 12.5 });
        }
        public string RecoverySourceIdentity => Identity;
        public string RecoveryRoomId => "room";
        public bool CanCaptureRecovery => CanCapture;
        public double RecoveryServerTime => ServerTime;
    }

    private static RecoverySystem Host(out Handler handler, out byte[] key, int limit = LIMIT)
    {
        handler = new Handler();
        key = RecoveryCipher.CreateKey();
        var codec = new RecoverySystem(handler) { MaximumPayloadBytes = limit };
        codec.SetKey(key);
        return codec;
    }

    private static RecoverySystem Successor(byte[] stored)
    {
        var codec = new RecoverySystem(new Handler { Identity = "next" }) { MaximumPayloadBytes = LIMIT };
        codec.Apply(stored);
        return codec;
    }

    private static string ExpectPlaceholder(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return "returned empty data";
        return RecoverySystem.IsPlaceholder(bytes) ? null : "did not return the placeholder";
    }

    private static string Open(RecoverySystem successor, byte[] key, RecoveryAnchor anchor, out RecoveryCheckpoint checkpoint)
    {
        return successor.TryCopyFreshStagedCheckpoint(new[] { key }, anchor, out checkpoint) ? null : successor.LastError ?? "rejected";
    }

    private static byte[] Edit(byte[] bytes, Action<JObject> change)
    {
        var json = JObject.Parse(Encoding.UTF8.GetString(bytes));
        change(json);
        return Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None));
    }

    private static bool Contains(byte[] haystack, string text)
    {
        var needle = Encoding.UTF8.GetBytes(text);
        for (var start = 0; start + needle.Length <= haystack.Length; start++)
        {
            var match = true;
            for (var index = 0; index < needle.Length && match; index++) match = haystack[start + index] == needle[index];
            if (match) return true;
        }
        return false;
    }
    #endregion

    #region H5 rotation window
    // A seals with key a. B restores, stores its new key b, and fails before capturing with b,
    // so storage still holds the a-sealed checkpoint. C sees both private keys and must pick a by KeyId.
    private static string RotationWindow()
    {
        var host = Host(out _, out var keyA);
        var stored = host.Generate();
        var successor = Successor(stored);
        if (!successor.TryCopyFreshStagedCheckpoint(new[] { keyA }, default, out var restored))
            return "B could not restore: " + successor.LastError;
        if (successor.OpenedKey == null || RecoveryCipher.ComputeKeyId(successor.OpenedKey) != RecoveryCipher.ComputeKeyId(keyA))
            return "B did not report the key that opened storage";
        if (!successor.AcceptSuccessorAuthority(restored.AuthorityEpoch + 1)) return "B did not accept authority";
        var stillStored = successor.Generate();
        if (Encoding.UTF8.GetString(stillStored) != Encoding.UTF8.GetString(stored))
            return "B without its own key did not keep the stored checkpoint";
        var keyB = RecoveryCipher.CreateKey();
        var next = Successor(stillStored);
        if (next.TryCopyFreshStagedCheckpoint(new[] { keyB }, default, out _))
            return "C opened an a-sealed checkpoint with only key b";
        return next.TryCopyFreshStagedCheckpoint(new[] { keyB, keyA }, default, out _) ? null : "C could not open with the sealing key: " + next.LastError;
    }
    #endregion

    #region H2
    private static string NoKeyPlaceholder()
    {
        var codec = new RecoverySystem(new Handler()) { MaximumPayloadBytes = LIMIT };
        return ExpectPlaceholder(codec.Generate()) ?? (codec.GeneratedRevision == 0 ? null : "captured without a key");
    }

    private static string CaptureDisabledPlaceholder()
    {
        var codec = Host(out var handler, out _);
        handler.CanCapture = false;
        return ExpectPlaceholder(codec.Generate());
    }

    private static string LimitPlaceholder()
    {
        var unknown = Host(out _, out _, 0);
        var failure = ExpectPlaceholder(unknown.Generate());
        if (failure != null) return "unknown limit " + failure;
        var tiny = Host(out _, out _, 50);
        failure = ExpectPlaceholder(tiny.Generate());
        if (failure != null) return "oversized " + failure;
        // With a previous complete checkpoint, an oversized capture falls back to it.
        var codec = Host(out _, out _);
        var complete = codec.Generate();
        codec.MaximumPayloadBytes = 50;
        var fallback = codec.Generate();
        return RecoverySystem.IsPlaceholder(fallback) || Encoding.UTF8.GetString(fallback) != Encoding.UTF8.GetString(complete)
            ? "oversized capture did not fall back to the last complete checkpoint" : null;
    }

    private static string CaptureThrows()
    {
        var codec = Host(out var handler, out _);
        handler.Throws = true;
        var failure = ExpectPlaceholder(codec.Generate());
        if (failure != null) return failure;
        if (string.IsNullOrEmpty(codec.LastError)) return "no error recorded";
        handler.Throws = false;
        var complete = codec.Generate();
        handler.Throws = true;
        var fallback = codec.Generate();
        return Encoding.UTF8.GetString(fallback) == Encoding.UTF8.GetString(complete) ? null : "did not fall back to the last complete checkpoint";
    }

    private static string PlaceholderIgnored()
    {
        var codec = new RecoverySystem(new Handler()) { MaximumPayloadBytes = LIMIT };
        var placeholder = codec.Generate();
        var successor = Successor(placeholder);
        if (successor.HasStagedCheckpoint) return "Apply staged a placeholder";
        if (successor.LastError != null) return "placeholder treated as corrupt: " + successor.LastError;
        if (codec.ConfirmStored(placeholder)) return "ConfirmStored accepted a placeholder";
        // A staged real checkpoint is not replaced by a later placeholder.
        var host = Host(out _, out _);
        var real = Successor(host.Generate());
        real.Apply(placeholder);
        return real.HasStagedCheckpoint ? null : "placeholder cleared a staged checkpoint";
    }

    private static string CountsCalls()
    {
        var codec = Host(out var handler, out _);
        codec.Generate();
        handler.CanCapture = false;
        codec.Generate();
        handler.CanCapture = true;
        handler.Throws = true;
        codec.Generate();
        return codec.GenerateCalls == 3 ? null : "counted " + codec.GenerateCalls;
    }
    #endregion

    #region H5
    private static string NoPlaintextAnswer()
    {
        var codec = Host(out _, out _);
        var bytes = codec.Generate();
        if (RecoverySystem.IsPlaceholder(bytes)) return "no checkpoint captured";
        if (Contains(bytes, SECRET_ANSWER)) return "answer found in plaintext";
        if (Contains(bytes, "Answers") || Contains(bytes, "\"State\"")) return "state structure visible";
        return null;
    }

    private static string RightKeyRestores()
    {
        var host = Host(out var handler, out var key);
        var stored = host.Generate();
        var successor = Successor(stored);
        var failure = Open(successor, key, default, out var checkpoint);
        if (failure != null) return failure;
        if (!JToken.DeepEquals(checkpoint.State, handler.CaptureRecoveryState())) return "state differs: " + checkpoint.State;
        if (checkpoint.SourceHostIdentity != "host" || checkpoint.AuthorityEpoch != 1 || checkpoint.Revision != 1 ||
            checkpoint.CapturedServerTime != 100) return "header differs";
        return successor.AcceptSuccessorAuthority(2) ? null : "successor authority not accepted";
    }

    private static string WrongKeyRejected()
    {
        var host = Host(out _, out _);
        var successor = Successor(host.Generate());
        return Open(successor, RecoveryCipher.CreateKey(), default, out _) == null ? "opened with a wrong key" : null;
    }

    private static string TamperedCipherRejected()
    {
        var host = Host(out _, out var key);
        var tampered = Edit(host.Generate(), json =>
        {
            var cipher = Convert.FromBase64String((string)json["Cipher"]);
            cipher[cipher.Length / 2] ^= 0x01;
            json["Cipher"] = Convert.ToBase64String(cipher);
        });
        var successor = Successor(tampered);
        if (!successor.HasStagedCheckpoint) return "header check rejected a well-formed envelope too early";
        return Open(successor, key, default, out _) == null ? "opened tampered ciphertext" : null;
    }

    private static string TamperedHeaderRejected()
    {
        var host = Host(out _, out var key);
        var stored = host.Generate();
        var edits = new (string Field, JToken Value)[] { ("CapturedServerTime", 1000.0), ("Revision", 5L),
            ("SourceHostIdentity", "intruder"), ("CapturedUnixMilliseconds", 1L), ("AuthorityEpoch", 3L) };
        foreach (var edit in edits)
        {
            var successor = Successor(Edit(stored, json => json[edit.Field] = edit.Value));
            if (!successor.HasStagedCheckpoint) return edit.Field + " edit was not staged (test setup)";
            if (Open(successor, key, default, out _) == null) return "opened with tampered " + edit.Field;
        }
        var swapped = Successor(Edit(stored, json => json["KeyId"] = "0000000000000000"));
        return Open(swapped, key, default, out _) == null ? "opened with a changed KeyId" : null;
    }

    private static string ReceiptExactBytes()
    {
        var host = Host(out _, out _);
        var first = host.Generate();
        var second = host.Generate();
        var forged = Edit(second, json => json["Mac"] = Convert.ToBase64String(new byte[32]));
        if (host.ConfirmStored(forged)) return "forged body confirmed";
        if (!host.ConfirmStored(first) || host.ConfirmedRevision != 1) return "exact older body not confirmed";
        if (!host.ConfirmStored(second) || host.ConfirmedRevision != 2) return "exact newer body not confirmed";
        return null;
    }

    private static string KeyRotation()
    {
        var host = Host(out _, out var oldKey);
        var successor = Successor(host.Generate());
        if (Open(successor, oldKey, default, out _) != null || !successor.AcceptSuccessorAuthority(2)) return "takeover failed";
        if (successor.HasKey) return "successor kept a key across the authority change";
        var beforeKey = successor.Generate();
        if (RecoverySystem.IsPlaceholder(beforeKey) || successor.GeneratedRevision != 0)
            return "successor captured before storing its own key";
        var newKey = RecoveryCipher.CreateKey();
        successor.SetKey(newKey);
        var rotated = successor.Generate();
        var next = new RecoverySystem(new Handler { Identity = "third" }) { MaximumPayloadBytes = LIMIT };
        next.Apply(rotated);
        if (Open(next, oldKey, default, out _) == null) return "old key opened a rotated checkpoint";
        var failure = Open(next, newKey, default, out var checkpoint);
        if (failure != null) return "new key failed: " + failure;
        return checkpoint.AuthorityEpoch == 2 && checkpoint.SourceHostIdentity == "next" ? null : "wrong rotated header";
    }
    #endregion

    #region H4
    private static string FreshWithinLimit()
    {
        var host = Host(out _, out var key);
        var stored = host.Generate();
        foreach (var anchorTime in new[] { 100.0, 115.0, 90.0, -5000.0 })
        {
            var failure = Open(Successor(stored), key, new RecoveryAnchor(1, anchorTime), out _);
            if (failure != null) return "anchor " + anchorTime + ": " + failure;
        }
        return null;
    }

    private static string StaleRejected()
    {
        var host = Host(out _, out var key);
        return Open(Successor(host.Generate()), key, new RecoveryAnchor(1, 116), out _) == null ? "accepted a 16 s old checkpoint" : null;
    }

    private static string NoAnchorWarns()
    {
        var host = Host(out _, out var key);
        var successor = Successor(host.Generate());
        if (Open(successor, key, default, out _) != null) return "rejected without an anchor";
        if (string.IsNullOrEmpty(successor.LastWarning)) return "no warning";
        var older = Successor(host.Generate());
        return Open(older, key, new RecoveryAnchor(0, 9999), out _) == null && older.LastWarning != null
            ? null : "unset anchor not treated as missing";
    }

    private static string NewerEpochRejected()
    {
        var host = Host(out _, out var key);
        return Open(Successor(host.Generate()), key, new RecoveryAnchor(2, 100), out _) == null ? "accepted under a newer authority" : null;
    }
    #endregion
}
