using System.Text;

namespace HuaciLangdu.Tts;

/// <summary>
/// Edge TTS 免费接口的 Sec-MS-GEC v2 签名算法。
/// 忠实移植自官方客户端脚本 edge-tts（MIT 协议，tools/edge-tts-ref/drm.py），
/// 输出必须与参考实现逐字节一致，由 EdgeDrmTests 用 Python 生成的向量校验。
/// </summary>
internal static class EdgeDrm
{
    internal const string TrustedClientToken = "6A5AA1D4EAFF4E9FB37E23D68491D6F4";
    internal const string ChromiumFullVersion = "143.0.3650.75";
    internal const string ChromiumMajorVersion = "143";
    internal const string SecMsGecVersion = "2-" + ChromiumFullVersion;

    private const double WinEpoch = 11644473600;
    private const double SToNs = 1e9;
    private const double GecInterval = 300;
    private const uint Mask = 0xFFFFFFFF;

    private static readonly uint[] Sha256Initial =
    {
        0x6A09E667, 0xBB67AE85, 0x3C6EF372, 0xA54FF53A,
        0x510E527F, 0x9B05688C, 0x1F83D9AB, 0x5BE0CD19,
    };

    private static readonly uint[] Sha256State =
    {
        0xFD9FBEA2, 0x91243CE7, 0xBE499094, 0xCD2E1E0A,
        0x6C006F49, 0x04BD35AB, 0xFEB0A7E4, 0x03EFFBD2,
    };

    private static readonly uint[] Sha256Schedule =
    {
        0xEB24BF9E, 0x1558691F, 0xA0C09EE2, 0x0CFA32BA,
        0xA622EE8C, 0xD1DD9491, 0xC0DD25A0, 0xF9E70AB6,
        0xF0C31573, 0x7058CE4E, 0x7188E606, 0x00E5AB33,
        0xD258B060, 0x72766564,
    };

    private static readonly uint[] Sha256RoundConstants =
    {
        0x428A2F98, 0x71374491, 0xB5C0FBCF, 0xE9B5DBA5,
        0x3956C25B, 0x59F111F1, 0x923F82A4, 0xAB1C5ED5,
        0xD807AA98, 0x12835B01, 0x243185BE, 0x550C7DC3,
        0x72BE5D74, 0x80DEB1FE, 0x9BDC06A7, 0xC19BF174,
        0xE49B69C1, 0xEFBE4786, 0x0FC19DC6, 0x240CA1CC,
        0x2DE92C6F, 0x4A7484AA, 0x5CB0A9DC, 0x76F988DA,
        0x983E5152, 0xA831C66D, 0xB00327C8, 0xBF597FC7,
        0xC6E00BF3, 0xD5A79147, 0x06CA6351, 0x14292967,
        0x27B70A85, 0x2E1B2138, 0x4D2C6DFC, 0x53380D13,
        0x650A7354, 0x766A0ABB, 0x81C2C92E, 0x92722C85,
        0xA2BFE8A1, 0xA81A664B, 0xC24B8B70, 0xC76C51A3,
        0xD192E819, 0xD6990624, 0xF40E3585, 0x106AA070,
        0x19A4C116, 0x1E376C08, 0x2748774C, 0x34B0BCB5,
        0x391C0CB3, 0x4ED8AA4A, 0x5B9CCA4F, 0x682E6FF3,
        0x748F82EE, 0x78A5636F, 0x84C87814, 0x8CC70208,
        0x90BEFFFA, 0xA4506CEB, 0xBEF9A3F7, 0xC67178F2,
    };

    private const uint Sha256Adjustment = 0xC9DC06A7;
    private const uint Sigma0Adjustment = 0x059C0B80;
    private const uint Sigma1Adjustment = 0x000B92C0;

    private static readonly (uint Coefficient, uint Offset)[] Cs64Coefficients =
    {
        (0xE82E91B1, 0xB32700D0), (0x44DE24C6, 0x88DFF51D), (0x3BEB65BC, 0x29514038),
        (0xC89C5933, 0xB328CBDF), (0x8D1EC211, 0xD405B4D5), (0x314EF5D5, 0x26E55F3C),
        (0xE92491B1, 0x607801C6), (0xF0A5B9D5, 0x82B2C1FB), (0x06064CF3, 0xFA51A3DA),
        (0xDA79FA60, 0x207CC464), (0xBED20560, 0x3C3C74F3), (0x89F9C9F8, 0xD2D14B61),
        (0x35FA38C6, 0xBB04A2C1), (0xCB49E3C6, 0xC5626167),
    };

    private const uint Cs64Factor = 0x82893933;
    private const uint Cs64Adjustment0 = 0xF2F90B1A;
    private const uint Cs64Adjustment1 = 0x0B1A0000;

    // 第 14 轮常量被替换为 SHA256Adjustment（与参考实现 _SHA256_BLOCK_CONSTANTS 对应）
    private static readonly uint[] Sha256BlockConstants = BuildBlockConstants();

    private static uint[] BuildBlockConstants()
    {
        var c = (uint[])Sha256RoundConstants.Clone();
        c[14] = Sha256Adjustment;
        return c;
    }

    /// <summary>按给定 Unix 秒生成 Sec-MS-GEC v2 令牌（CS64-SHA256 两段大写十六进制）。</summary>
    internal static string GenerateToken(double unixSeconds)
    {
        var (sha, cs64) = GenerateParts(unixSeconds);
        return $"{cs64}-{sha}";
    }

    internal static string GenerateToken() =>
        GenerateToken(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    internal static (string Sha, string Cs64) GenerateParts(double unixSeconds)
    {
        var ticks = unixSeconds + WinEpoch;
        ticks -= ticks % GecInterval;
        ticks *= SToNs / 100;
        var ticksText = ticks.ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
        var data = Encoding.ASCII.GetBytes(ticksText + TrustedClientToken);
        var digest = Sha256Digest(data);
        var (cs64A, cs64B) = Cs64Digest(data, digest);
        Span<byte> cs64Bytes = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cs64Bytes, cs64A);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cs64Bytes[4..], cs64B);
        var cs64 = Convert.ToHexString(cs64Bytes);
        var sha = string.Concat(digest.Select(b => b.ToString("X2")));
        return (sha, cs64);
    }

    private static uint Rol16(uint value) => (uint)((value << 16) | (value >> 16));

    private static uint[] WordsLe4Even(byte[] data)
    {
        var pad = (4 - data.Length % 4) % 4;
        var padded = new byte[data.Length + pad];
        Array.Copy(data, padded, data.Length);
        var count = padded.Length / 4;
        var words = new uint[count];
        for (var i = 0; i < count; i++)
            words[i] = BitConverter.ToUInt32(padded, i * 4);
        if (words.Length % 2 != 0)
            Array.Resize(ref words, words.Length + 1);
        return words;
    }

    private static uint Sigma0(uint value) =>
        (uint)((value >> 7) ^ (value << 25) ^ (value >> 18) ^ (value << 14) ^ (value >> 3));

    private static uint Sigma1(uint value) =>
        (uint)((value >> 17) ^ (value << 15) ^ (value >> 19) ^ (value << 13) ^ (value >> 10));

    private static uint[] Sha256Rounds(uint[] state, uint[] words, int firstRound = 0)
    {
        var (a, b, c, d, e, f, g, h) = (state[0], state[1], state[2], state[3], state[4], state[5], state[6], state[7]);
        var constants = firstRound == 14 ? Sha256BlockConstants : Sha256RoundConstants;
        var aligned = Math.Min(64, ((firstRound + 7) / 8) * 8);
        for (var index = firstRound; index < aligned; index++)
        {
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index);
        }
        for (var index = aligned; index < 64; index += 8)
        {
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 1);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 2);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 3);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 4);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 5);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 6);
            (a, b, c, d, e, f, g, h) = RoundStep(a, b, c, d, e, f, g, h, constants, words, index + 7);
        }
        return new[] { a, b, c, d, e, f, g, h };
    }

    private static (uint, uint, uint, uint, uint, uint, uint, uint) RoundStep(
        uint a, uint b, uint c, uint d, uint e, uint f, uint g, uint h,
        uint[] constants, uint[] words, int index)
    {
        var rotE = (ulong)e * 0x100000001UL;
        var rotA = (ulong)a * 0x100000001UL;
        var t1 = (ulong)h
            + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25))
            + (g ^ (e & (f ^ g)))
            + constants[index]
            + words[index];
        var t2 = ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((a & b) | (c & (a | b)));
        var newA = (uint)((t1 + t2) & Mask);
        var newE = (uint)((d + t1) & Mask);
        return (newA, a, b, c, newE, e, f, g);
    }

    private static void ExpandSha256Schedule(uint[] words, int firstWord = 16)
    {
        for (var index = firstWord; index < 64; index++)
        {
            ulong x = words[index - 2], y = words[index - 15];
            var sigma1 = (x >> 17) ^ (x << 15) ^ (x >> 19) ^ (x << 13) ^ (x >> 10);
            var sigma0 = (y >> 7) ^ (y << 25) ^ (y >> 18) ^ (y << 14) ^ (y >> 3);
            words[index] = (uint)((sigma1 + words[index - 7] + sigma0 + words[index - 16]) & Mask);
        }
    }

    private static uint[] Sha256Init(byte[] head7)
    {
        var words = new List<uint>(new uint[14]);
        words.Add((uint)((head7[0] << 16) | (head7[1] << 8) | head7[2]));
        words.Add((uint)((head7[3] << 24) | (head7[4] << 16) | (head7[5] << 8) | head7[6]));
        for (var index = 16; index < 30; index++)
        {
            var value = Sha256Schedule[index - 16];
            if (index - 2 >= 14)
                value += index == 16
                    ? (uint)(Sigma1(words[index - 2]) ^ Sigma1Adjustment)
                    : Sigma1(words[index - 2]);
            if (index - 7 >= 14)
                value += words[index - 7];
            if (index - 15 >= 14)
                value += index == 29
                    ? (uint)(Sigma0(words[index - 15]) ^ Sigma0Adjustment)
                    : Sigma0(words[index - 15]);
            words.Add(value & Mask);
        }
        words.Add((uint)((Sigma1(words[28]) + (ulong)words[23] + Sigma0(words[15]) + words[14]
            + Sha256Adjustment - Sha256RoundConstants[14]) & Mask));
        var arr = new uint[64];
        words.CopyTo(arr);
        ExpandSha256Schedule(arr, 31);
        var working = Sha256Rounds(Sha256State, arr, 14);
        var result = new uint[8];
        for (var i = 0; i < 8; i++)
            result[i] = (Sha256Initial[i] + working[i]) & Mask;
        return result;
    }

    private static byte[] Sha256Digest(byte[] data)
    {
        if (data.Length < 7)
            throw new ArgumentException("Token 数据至少 7 字节");
        var length = 57 + data.Length;
        using var ms = new MemoryStream();
        ms.Write(data, 7, data.Length - 7);
        ms.WriteByte(0x80);
        var zeroCount = ((55 - length) % 64 + 64) % 64;
        ms.Write(new byte[zeroCount]);
        var bitLen = (ulong)length * 8;
        for (var shift = 56; shift >= 0; shift -= 8)
            ms.WriteByte((byte)(bitLen >> shift));

        var state = Sha256Init(data.Take(7).ToArray());
        var padded = ms.ToArray();
        for (var offset = 0; offset < padded.Length; offset += 64)
        {
            var words = new uint[64];
            for (var i = 0; i < 16; i++)
            {
                var p = offset + i * 4;
                words[i] = (uint)((padded[p] << 24) | (padded[p + 1] << 16) | (padded[p + 2] << 8) | padded[p + 3]);
            }
            ExpandSha256Schedule(words);
            var working = Sha256Rounds(state, words);
            for (var i = 0; i < 8; i++)
                state[i] = (state[i] + working[i]) & Mask;
        }
        var digest = new byte[32];
        for (var i = 0; i < 8; i++)
        {
            digest[i * 4] = (byte)(state[i] >> 24);
            digest[i * 4 + 1] = (byte)(state[i] >> 16);
            digest[i * 4 + 2] = (byte)(state[i] >> 8);
            digest[i * 4 + 3] = (byte)state[i];
        }
        return digest;
    }

    private static (uint, uint) Cs64Digest(byte[] data, byte[] digest)
    {
        var keyA = (uint)(digest[0] | (digest[1] << 8) | (digest[2] << 16) | (digest[3] << 24)) | 1;
        var keyB = (uint)(digest[4] | (digest[5] << 8) | (digest[6] << 16) | (digest[7] << 24)) | 1;
        var factorA = (uint)((UInt128)keyA * Cs64Factor & Mask);
        var factorB = (uint)((UInt128)keyB * Cs64Factor & Mask);

        var terms = new List<uint>(Cs64Coefficients.Length);
        var offsets = new List<uint>(Cs64Coefficients.Length);
        var i = 0;
        foreach (var (coefficient, offset) in Cs64Coefficients)
        {
            terms.Add((uint)((UInt128)coefficient * (i % 2 == 0 ? factorA : factorB) & Mask));
            offsets.Add(offset);
            i++;
        }

        var dataWords = WordsLe4Even(new byte[] { 0 }.Concat(data).ToArray());
        for (var index = 0; index < dataWords.Length; index++)
        {
            var word = dataWords[index];
            var even = index % 2 == 0;
            UInt128 term = (UInt128)word * (even ? keyA : keyB);
            var offset = (uint)((UInt128)Rol16(word) * (even ? 0xEF0569FBu : 0xC31713DBu) & Mask);
            if (index == 0)
            {
                term += (UInt128)Cs64Adjustment0 * factorA;
                offset = (uint)((UInt128)offset + Cs64Adjustment1 & Mask);
            }
            terms.Add((uint)(term & Mask));
            offsets.Add(offset);
        }

        uint swapAcc = 0, swapLast = 0, state = 0;
        ulong acc = 0;
        for (var index = 0; index < terms.Count; index += 2)
        {
            var x = terms[index];
            var y = terms[index + 1];
            var t = Rol16((uint)((offsets[index] + x) & Mask));
            var q = (uint)((UInt128)t * 0x76F50F34 & Mask);
            swapAcc = (uint)((swapAcc + (uint)((UInt128)Rol16(q) * 0xC3EFEA97 + q & Mask)) & Mask);
            t = Rol16((uint)((offsets[index + 1] + y) & Mask));
            q = (uint)((UInt128)t * 0x1881CE3C & Mask);
            swapLast = (uint)((UInt128)Rol16(q) * 0x35BD1EC9 + q & Mask);
            swapAcc = (swapAcc + swapLast) & Mask;

            state = (uint)((UInt128)state * keyA + x & Mask);
            state = (uint)((UInt128)Rol16(state) * 0xCF98B111 & Mask);
            state = (uint)((UInt128)Rol16(state) * 0x87085B9F & Mask);
            state = (uint)((UInt128)Rol16(state) * 0x12CEB96D & Mask);
            state = (uint)((UInt128)Rol16(state) * 0x257E1D83 & Mask);
            acc += state;
            var tk = (uint)((UInt128)state * keyB + y & Mask);
            tk = (uint)((UInt128)Rol16(tk) * 0xA27416F5 & Mask);
            tk = (uint)((UInt128)Rol16(tk) * 0xD38396FF & Mask);
            state = (uint)((UInt128)Rol16((uint)((UInt128)Rol16(tk) * 0x7C932B89 & Mask)) * 0xBFA49F69 & Mask);
            acc = (acc + state) & Mask;
        }
        return (swapLast ^ state, (uint)(swapAcc ^ acc));
    }
}
