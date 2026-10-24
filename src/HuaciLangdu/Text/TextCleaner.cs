using System.Text;
using System.Text.RegularExpressions;

namespace HuaciLangdu.Text;

/// <summary>
/// 文本过滤器（设计文档第 2 节规则）：
/// 网址/邮箱 → 「链接」；只保留字母、数字、逗号、句号；其余符号全部删除；空白合并；过滤后为空返回 null。
/// </summary>
public static class TextCleaner
{
    private const string LinkWord = " 链接 ";

    // 结尾不吞中文标点，避免把「（https://x.com）」整个括号吞掉
    private const string UrlTailClass = @"，。、；：！？（）【】《》""'<>「」】〕";

    private static readonly Regex EmailRegex = new(
        @"\b[\w.+-]+@[\w-]+(?:\.[\w-]+)+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SchemeUrlRegex = new(
        $@"\b(?:https?|ftp)://[^ \t\r\n{UrlTailClass}]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex WwwUrlRegex = new(
        $@"\bwww\.[^ \t\r\n{UrlTailClass}]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // 裸域名（如 baidu.com、xx.com/path）；用常见顶级域白名单，避免误伤「3.5.2」「main.js」这类
    private static readonly Regex BareDomainRegex = new(
        $@"(?<![\w@.\-])(?:[a-zA-Z0-9-]+\.)+(?:com|cn|net|org|io|dev|ai|co|me|top|xyz|info|app|gov|edu|tv|cc|site|online|shop|tech)(?![\w-])(?:/[^ \t\r\n{UrlTailClass}]*)?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex MultiSpaceRegex = new(@" {2,}", RegexOptions.Compiled);

    /// <summary>清洗选区文本；没有可读内容时返回 null。</summary>
    public static string? Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var s = raw;
        s = EmailRegex.Replace(s, LinkWord);
        s = SchemeUrlRegex.Replace(s, LinkWord);
        s = WwwUrlRegex.Replace(s, LinkWord);
        s = BareDomainRegex.Replace(s, LinkWord);
        s = s.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');

        // 白名单：字母（含中文）、数字、逗号、句号，其余符号一律丢弃
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '，' || ch == ',' || ch == '。' || ch == '.')
                sb.Append(ch);
        }

        var cleaned = sb.ToString();
        cleaned = MultiSpaceRegex.Replace(cleaned, " ");
        // 连续重复标点压成一个（「你好，，，」→「你好，」）
        cleaned = Regex.Replace(cleaned, @"，{2,}", "，");
        cleaned = Regex.Replace(cleaned, @"。{2,}", "。");
        cleaned = Regex.Replace(cleaned, @"\.{2,}", ".");
        cleaned = cleaned.Trim();

        // 只剩标点/空格 → 没有可读内容
        if (cleaned.Length == 0 || !cleaned.Any(char.IsLetterOrDigit))
            return null;

        return cleaned;
    }
}
