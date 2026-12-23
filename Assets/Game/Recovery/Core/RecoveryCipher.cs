using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace NamePlaceThing.Recovery
{
    // AES-256-CBC with a random IV, then HMAC-SHA256 over the envelope header, IV and ciphertext.
    // AesGcm is avoided because Unity's Mono runtime may not provide it.
    public sealed class RecoveryCipher
    {
        public const int KEY_BYTES = 32;
        private const int IV_BYTES = 16;
        private const int MAC_BYTES = 32;
        private const int KEY_ID_BYTES = 8;
        private const string MAC_FORMAT = "npt-recovery-mac-v1";
        private static readonly byte[] ENCRYPTION_LABEL = Encoding.UTF8.GetBytes("npt-recovery-encryption-key-v1");
        private static readonly byte[] MAC_LABEL = Encoding.UTF8.GetBytes("npt-recovery-mac-key-v1");
        private readonly byte[] _encryptionKey;
        private readonly byte[] _macKey;

        public string KeyId { get; }

        public RecoveryCipher(byte[] masterKey)
        {
            if (masterKey == null || masterKey.Length != KEY_BYTES)
                throw new ArgumentException("A recovery key must be " + KEY_BYTES + " bytes.");
            _encryptionKey = Derive(masterKey, ENCRYPTION_LABEL);
            _macKey = Derive(masterKey, MAC_LABEL);
            KeyId = ComputeKeyId(masterKey);
        }

        #region Keys
        public static byte[] CreateKey()
        {
            var key = new byte[KEY_BYTES];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(key);
            return key;
        }

        public static string ComputeKeyId(byte[] masterKey)
        {
            byte[] hash;
            using (var sha256 = SHA256.Create()) hash = sha256.ComputeHash(masterKey);
            var text = new StringBuilder(KEY_ID_BYTES * 2);
            for (var index = 0; index < KEY_ID_BYTES; index++) text.Append(hash[index].ToString("x2"));
            return text.ToString();
        }

        private static byte[] Derive(byte[] masterKey, byte[] label)
        {
            using (var hmac = new HMACSHA256(masterKey)) return hmac.ComputeHash(label);
        }
        #endregion

        #region Seal and open
        // Fills KeyId, Iv, Cipher and Mac. Header fields must already be set: the MAC covers them.
        public void Seal(RecoveryEnvelope envelope, byte[] plaintext)
        {
            var iv = new byte[IV_BYTES];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(iv);
            byte[] cipher;
            using (var aes = CreateAes())
            using (var encryptor = aes.CreateEncryptor(_encryptionKey, iv))
                cipher = encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length);
            envelope.KeyId = KeyId;
            envelope.Iv = Convert.ToBase64String(iv);
            envelope.Cipher = Convert.ToBase64String(cipher);
            envelope.Mac = Convert.ToBase64String(ComputeMac(envelope, iv, cipher));
        }

        public bool TryOpen(RecoveryEnvelope envelope, out byte[] plaintext, out string error)
        {
            plaintext = null;
            error = null;
            if (envelope == null || envelope.KeyId != KeyId)
            {
                error = "The checkpoint was sealed with a different recovery key.";
                return false;
            }
            try
            {
                var iv = Convert.FromBase64String(envelope.Iv);
                var cipher = Convert.FromBase64String(envelope.Cipher);
                var mac = Convert.FromBase64String(envelope.Mac);
                if (iv.Length != IV_BYTES || mac.Length != MAC_BYTES || cipher.Length == 0 || cipher.Length % IV_BYTES != 0)
                {
                    error = "The sealed checkpoint is malformed.";
                    return false;
                }
                // Verify before decrypting (encrypt-then-MAC).
                if (!FixedTimeEquals(ComputeMac(envelope, iv, cipher), mac))
                {
                    error = "The checkpoint failed authentication.";
                    return false;
                }
                using (var aes = CreateAes())
                using (var decryptor = aes.CreateDecryptor(_encryptionKey, iv))
                    plaintext = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
                return true;
            }
            catch (Exception exception)
            {
                error = "The sealed checkpoint could not be opened: " + exception.Message;
                plaintext = null;
                return false;
            }
        }
        #endregion

        #region Helpers
        private static Aes CreateAes()
        {
            var aes = Aes.Create();
            aes.KeySize = KEY_BYTES * 8;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            return aes;
        }

        private byte[] ComputeMac(RecoveryEnvelope envelope, byte[] iv, byte[] cipher)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                {
                    // Every field is length-prefixed or fixed-size, so no two headers share an encoding.
                    writer.Write(MAC_FORMAT);
                    writer.Write(envelope.SchemaVersion);
                    writer.Write(envelope.AuthorityEpoch);
                    writer.Write(envelope.Revision);
                    WriteText(writer, envelope.SourceHostIdentity);
                    WriteText(writer, envelope.RoomId);
                    writer.Write(envelope.CapturedUnixMilliseconds);
                    writer.Write(BitConverter.DoubleToInt64Bits(envelope.CapturedServerTime));
                    WriteText(writer, envelope.KeyId);
                    writer.Write(iv.Length);
                    writer.Write(iv);
                    writer.Write(cipher.Length);
                    writer.Write(cipher);
                }
                using (var hmac = new HMACSHA256(_macKey)) return hmac.ComputeHash(stream.ToArray());
            }
        }

        private static void WriteText(BinaryWriter writer, string value)
        {
            writer.Write(value != null);
            writer.Write(value ?? string.Empty);
        }

        private static bool FixedTimeEquals(byte[] expected, byte[] actual)
        {
            if (expected.Length != actual.Length) return false;
            var difference = 0;
            for (var index = 0; index < expected.Length; index++) difference |= expected[index] ^ actual[index];
            return difference == 0;
        }
        #endregion
    }
}
