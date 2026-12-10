using System.Globalization;

namespace HuaciLangdu.Update;

/// <summary>
/// 版本号比较。接受 v 前缀、构建元数据（+ 之后）和预发布后缀（- 之后）。
/// 数字段按数值比，所以 0.10.0 大于 0.9.0；缺段当 0，因此 0.2.2 等于 0.2.2.0。
/// 预发布版低于同号正式版。
/// </summary>
internal readonly struct AppVersion : IComparable<AppVersion>
{
    private readonly long[] _numbers;
    private readonly string[] _pre;

    private AppVersion(long[] numbers, string[] pre)
    {
        _numbers = numbers;
        _pre = pre;
    }

    public static bool TryParse(string? text, out AppVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var core = text.Trim();
        if (core.Length > 0 && (core[0] == 'v' || core[0] == 'V'))
            core = core[1..];

        var plus = core.IndexOf('+');
        if (plus >= 0)
            core = core[..plus];
        if (core.Length == 0) return false;

        string[] pre = [];
        var dash = core.IndexOf('-');
        if (dash >= 0)
        {
            var preText = core[(dash + 1)..];
            core = core[..dash];
            if (core.Length == 0) return false;
            pre = preText.Split('.');
        }

        var parts = core.Split('.');
        if (parts.Length == 0) return false;
        var numbers = new long[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !long.TryParse(parts[i], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var n) || n < 0)
                return false;
            numbers[i] = n;
        }

        version = new AppVersion(numbers, pre);
        return true;
    }

    /// <summary>展示用标签，统一成小写 v 前缀，并去掉 + 后面的构建元数据。</summary>
    public static string ToDisplayTag(string raw)
    {
        var t = raw.Trim();
        if (t.Length > 0 && (t[0] == 'v' || t[0] == 'V'))
            t = t[1..];
        var plus = t.IndexOf('+');
        if (plus >= 0)
            t = t[..plus];
        return "v" + t;
    }

    public int CompareTo(AppVersion other)
    {
        var mine = _numbers ?? [];
        var theirs = other._numbers ?? [];
        var n = Math.Max(mine.Length, theirs.Length);
        for (var i = 0; i < n; i++)
        {
            var a = i < mine.Length ? mine[i] : 0;
            var b = i < theirs.Length ? theirs[i] : 0;
            if (a != b) return a.CompareTo(b);
        }

        var myPre = _pre ?? [];
        var theirPre = other._pre ?? [];
        var aPre = myPre.Length > 0;
        var bPre = theirPre.Length > 0;
        if (aPre != bPre) return aPre ? -1 : 1;

        var m = Math.Min(myPre.Length, theirPre.Length);
        for (var i = 0; i < m; i++)
        {
            var c = CompareIdentifier(myPre[i], theirPre[i]);
            if (c != 0) return c;
        }
        return myPre.Length.CompareTo(theirPre.Length);
    }

    public static bool operator >(AppVersion left, AppVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(AppVersion left, AppVersion right) => left.CompareTo(right) < 0;

    private static int CompareIdentifier(string a, string b)
    {
        var aNum = IsNumeric(a, out var an);
        var bNum = IsNumeric(b, out var bn);
        if (aNum && bNum) return an.CompareTo(bn);
        if (aNum != bNum) return aNum ? -1 : 1;
        return string.CompareOrdinal(a, b);
    }

    private static bool IsNumeric(string text, out long value)
    {
        value = 0;
        if (text.Length == 0) return false;
        foreach (var ch in text)
        {
            if (ch < '0' || ch > '9') return false;
        }
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
