using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HuaciLangdu.Tts;

/// <summary>微软免费在线音色的一条信息。</summary>
internal sealed record EdgeVoice(string Name, string Gender, string FriendlyName, string Locale = "", string LocaleName = "")
{
    /// <summary>从音色名解析语言代码（如 zh-CN-XiaoxiaoNeural → zh-CN）。</summary>
    public string LocaleCode
    {
        get
        {
            if (Locale.Length > 0) return Locale;
            var parts = Name.Split('-');
            return parts.Length >= 2 ? parts[0] + "-" + parts[1] : "";
        }
    }

    private static readonly Dictionary<string, string> LocaleZh = new()
    {
        ["zh-CN"] = "中文（大陆）", ["zh-TW"] = "中文（台湾）", ["zh-HK"] = "中文（香港）",
        ["en-US"] = "英语（美国）", ["en-GB"] = "英语（英国）", ["ja-JP"] = "日语",
        ["ko-KR"] = "韩语", ["fr-FR"] = "法语", ["de-DE"] = "德语", ["es-ES"] = "西班牙语",
        ["ru-RU"] = "俄语", ["pt-BR"] = "葡萄牙语", ["it-IT"] = "意大利语", ["th-TH"] = "泰语",
        ["vi-VN"] = "越南语", ["ar-SA"] = "阿拉伯语", ["hi-IN"] = "印地语", ["id-ID"] = "印尼语",
        ["tr-TR"] = "土耳其语", ["nl-NL"] = "荷兰语", ["pl-PL"] = "波兰语", ["sv-SE"] = "瑞典语",
    };

    /// <summary>语言下拉框显示：中文（大陆）/ en-CA English (Canada)。</summary>
    public string LocaleDisplay =>
        LocaleZh.TryGetValue(LocaleCode, out var zh)
            ? zh
            : (LocaleName.Length > 0 ? $"{LocaleCode} {LocaleName}" : LocaleCode);

    /// <summary>常见中文音色的中文名（音色库展示用）。</summary>
    private static readonly Dictionary<string, string> ZhAliases = new()
    {
        ["Xiaoxiao"] = "晓晓", ["Yunxi"] = "云希", ["Xiaoyi"] = "晓伊",
        ["Yunjian"] = "云健", ["Yunxia"] = "云夏", ["Yunyang"] = "云扬",
        ["Yunze"] = "云泽", ["Xiaobei"] = "晓北", ["Xiaoni"] = "晓妮",
        ["Yunfeng"] = "云枫", ["Xiaomeng"] = "晓梦",
        ["Xiaochen"] = "晓辰", ["Xiaomo"] = "晓墨",
    };

    /// <summary>音色下拉框/菜单里的友好显示：晓晓（中文·女声）。</summary>
    public override string ToString()
    {
        var parts = Name.Split('-');
        var alias = parts.Length > 0 ? parts[^1].Replace("Neural", "") : Name;
        var zh = parts.Length > 1 && parts[0] == "zh" ? "中文"
            : parts.Length > 1 ? parts[0] + "-" + parts[1] : "";
        var display = ZhAliases.TryGetValue(alias, out var cn) ? cn : alias;
        var gender = Gender == "Female" ? "女声" : Gender == "Male" ? "男声" : "";
        var suffix = gender.Length > 0 ? $"·{gender}" : "";
        return $"{display}（{zh}{suffix}）";
    }
}

/// <summary>
/// Edge 免费 TTS 客户端：WebSocket 取回 mp3 音频。
/// 协议对照官方脚本 edge-tts（MIT，见 tools/edge-tts-ref）。
/// </summary>
internal sealed class EdgeTtsClient : IDisposable
{
    private const string BaseUrl = "speech.platform.bing.com/consumer/speech/synthesize/readaloud";
    private const int MaxCharsPerSegment = 900;

    private static readonly HttpClient Http = CreateHttp();

    /// <summary>接口异常时的固定备选音色（保证下拉框永远可选）。</summary>
    internal static readonly EdgeVoice[] FallbackVoices =
    {
        new("zh-CN-XiaoxiaoNeural", "Female", "晓晓（女声，在线）"),
        new("zh-CN-YunxiNeural", "Male", "云希（男声，在线）"),
        new("zh-CN-XiaoyiNeural", "Female", "晓伊（女声，在线）"),
        new("zh-CN-YunjianNeural", "Male", "云健（男声，在线）"),
        new("zh-CN-YunxiaNeural", "Male", "云夏（男声，在线）"),
        new("zh-CN-YunyangNeural", "Male", "云扬（男声，在线）"),
        new("zh-CN-YunzeNeural", "Male", "云泽（男声，在线）"),
    };

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{EdgeDrm.ChromiumMajorVersion}.0.0.0 Safari/537.36 Edg/{EdgeDrm.ChromiumMajorVersion}.0.0.0");
        return h;
    }

    /// <summary>语速倍率（0.1~3.0）→ SSML 百分比（0.1倍=-90%，3倍=+200%）。</summary>
    internal static string RatePercent(double multiplier)
    {
        var pct = (Math.Clamp(multiplier, 0.1, 3.0) - 1.0) * 100.0;
        return FormattableString.Invariant($"{(pct >= 0 ? "+" : "")}{pct:0}%");
    }

    /// <summary>拉取在线音色列表；失败返回 null（调用方用 FallbackVoices）。</summary>
    internal static async Task<List<EdgeVoice>?> FetchVoicesAsync(CancellationToken ct = default)
    {
        try
        {
            var url = $"https://{BaseUrl}/voices/list?trustedclienttoken={EdgeDrm.TrustedClientToken}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Origin", "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold");
            req.Headers.TryAddWithoutValidation("Accept", "*/*");
            req.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
            req.Headers.TryAddWithoutValidation("Cookie", $"muid={Convert.ToHexString(RandomNumberGenerator.GetBytes(16))};");
            using var resp = await Http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var list = new List<EdgeVoice>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var name = item.TryGetProperty("ShortName", out var sn) ? sn.GetString() ?? "" : "";
                if (name.Length == 0)
                    name = item.GetProperty("Name").GetString() ?? "";
                if (name.Length == 0) continue;
                var gender = item.TryGetProperty("Gender", out var g) ? g.GetString() ?? "" : "";
                var friendly = item.TryGetProperty("FriendlyName", out var f) ? f.GetString() ?? "" : "";
                var locale = item.TryGetProperty("Locale", out var lo) ? lo.GetString() ?? "" : "";
                var localeName = item.TryGetProperty("LocaleName", out var ln) ? ln.GetString() ?? "" : "";
                list.Add(new EdgeVoice(name, gender, friendly, locale, localeName));
            }
            return list.Count > 0 ? list : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>把文本合成 mp3 字节（自动按句切分长文本并拼接）。</summary>
    internal async Task<byte[]> SynthesizeAsync(string text, string voice, double rateMultiplier, CancellationToken ct)
    {
        var segments = SplitText(text, MaxCharsPerSegment);
        using var ms = new MemoryStream();
        foreach (var segment in segments)
        {
            var chunk = await SynthesizeSegmentAsync(segment, voice, rateMultiplier, ct);
            if (chunk.Length == 0)
                throw new InvalidOperationException("在线音色没有返回音频");
            ms.Write(chunk);
        }
        return ms.ToArray();
    }

    /// <summary>按句边界切分；优先在句末标点和换行处断开。</summary>
    internal static List<string> SplitText(string text, int maxChars)
    {
        var result = new List<string>();
        if (text.Length <= maxChars)
        {
            if (text.Length > 0) result.Add(text);
            return result;
        }
        var start = 0;
        while (start < text.Length)
        {
            if (text.Length - start <= maxChars)
            {
                result.Add(text[start..]);
                break;
            }
            var cut = -1;
            for (var i = start + maxChars; i > start + maxChars / 2; i--)
            {
                var c = text[i];
                if (c is '。' or '！' or '？' or '；' or '.' or '!' or '?' or ';' or '\n')
                {
                    cut = i + 1;
                    break;
                }
            }
            if (cut <= 0) cut = start + maxChars;
            result.Add(text[start..cut]);
            start = cut;
        }
        return result;
    }

    private static async Task<byte[]> SynthesizeSegmentAsync(string text, string voice, double rate, CancellationToken ct)
    {
        var connectionId = Convert.ToHexString(Guid.NewGuid().ToByteArray());
        var url = $"wss://{BaseUrl}/edge/v1?TrustedClientToken={EdgeDrm.TrustedClientToken}" +
                  $"&ConnectionId={connectionId}" +
                  $"&Sec-MS-GEC={EdgeDrm.GenerateToken()}" +
                  $"&Sec-MS-GEC-Version={EdgeDrm.SecMsGecVersion}";

        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Pragma", "no-cache");
        ws.Options.SetRequestHeader("Cache-Control", "no-cache");
        ws.Options.SetRequestHeader("Origin", "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold");
        ws.Options.SetRequestHeader("User-Agent",
            $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{EdgeDrm.ChromiumMajorVersion}.0.0.0 Safari/537.36 Edg/{EdgeDrm.ChromiumMajorVersion}.0.0.0");
        ws.Options.SetRequestHeader("Accept-Language", "en-US,en;q=0.9");
        ws.Options.SetRequestHeader("Cookie", $"muid={Convert.ToHexString(RandomNumberGenerator.GetBytes(16))};");

        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(TimeSpan.FromSeconds(10));
        await ws.ConnectAsync(new Uri(url), connectCts.Token);

        var requestId = Convert.ToHexString(Guid.NewGuid().ToByteArray());
        var timestamp = DateTime.UtcNow.ToString(
            "ddd MMM dd yyyy HH:mm:ss 'GMT+0000 (Coordinated Universal Time)'",
            System.Globalization.CultureInfo.InvariantCulture);

        var config =
            $"X-Timestamp:{timestamp}\r\n" +
            "Content-Type:application/json; charset=utf-8\r\n" +
            "Path:speech.config\r\n\r\n" +
            "{\"context\":{\"synthesis\":{\"audio\":{\"metadataoptions\":" +
            "{\"sentenceBoundaryEnabled\":\"true\",\"wordBoundaryEnabled\":\"false\"}," +
            "\"outputFormat\":\"audio-24khz-48kbitrate-mono-mp3\"}}}}\r\n";
        await SendTextAsync(ws, config, ct);

        var escaped = EscapeXml(text);
        var ssml =
            $"X-RequestId:{requestId}\r\n" +
            "Content-Type:application/ssml+xml\r\n" +
            $"X-Timestamp:{timestamp}Z\r\n" +
            "Path:ssml\r\n\r\n" +
            $"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>" +
            $"<voice name='{voice}'>" +
            $"<prosody pitch='+0%' rate='{RatePercent(rate)}' volume='+0%'>{escaped}" +
            "</prosody></voice></speak>";
        await SendTextAsync(ws, ssml, ct);

        using var recvCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        recvCts.CancelAfter(TimeSpan.FromSeconds(60));
        using var audio = new MemoryStream();
        var buffer = new byte[16 * 1024];
        var headerBuffer = new MemoryStream();
        var debugLog = new StringBuilder();

        while (ws.State == WebSocketState.Open)
        {
            headerBuffer.SetLength(0);
            WebSocketReceiveResult result;
            // 读完一整帧（可能分多段到达）
            do
            {
                result = await ws.ReceiveAsync(buffer, recvCts.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    debugLog.AppendLine($"CLOSE {result.CloseStatus} {result.CloseStatusDescription}");
                    goto Done;
                }
                headerBuffer.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            var frame = headerBuffer.ToArray();
            if (result.MessageType == WebSocketMessageType.Binary)
            {
                // 二进制帧格式：2 字节大端头部长度 + 头部文本 + mp3 数据
                if (frame.Length < 2) continue;
                var headerLen = (frame[0] << 8) | frame[1];
                if (headerLen <= 0 || 2 + headerLen > frame.Length) continue;
                var headers = Encoding.UTF8.GetString(frame, 2, headerLen);
                if (headers.Contains("Path:audio", StringComparison.Ordinal))
                {
                    audio.Write(frame, 2 + headerLen, frame.Length - 2 - headerLen);
                }
                else
                {
                    debugLog.AppendLine($"BIN other: {headers.Replace("\r\n", "; ")}");
                }
            }
            else
            {
                var headers = Encoding.UTF8.GetString(frame);
                debugLog.AppendLine($"TEXT: {headers.Replace("\r\n", "; ")[..Math.Min(300, headers.Length)]}");
                if (headers.Contains("Path:turn.end", StringComparison.Ordinal))
                    break;
            }
        }
    Done:
        if (audio.Length == 0)
            throw new InvalidOperationException($"在线音色没有返回音频。服务端响应：{debugLog}");
        return audio.ToArray();
    }

    private static async Task SendTextAsync(ClientWebSocket ws, string message, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(message);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
    }

    /// <summary>定位帧头结束位置（\r\n\r\n）；找不到返回 -1。</summary>
    internal static int IndexOfHeaderEnd(byte[] data)
    {
        for (var i = 0; i + 3 < data.Length; i++)
        {
            if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
                return i;
        }
        return -1;
    }

    /// <summary>转义 XML，并剔除服务不支持的控制字符。</summary>
    internal static string EscapeXml(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            var code = ch;
            // 服务不支持的控制字符区段（对照 edge-tts remove_incompatible_characters）
            if (code <= '\b' || (code >= '\x0B' && code <= '\x0C') || (code >= '\x0E' && code <= '\x1F'))
                continue;
            sb.Append(code switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&apos;",
                _ => code.ToString(),
            });
        }
        return sb.ToString();
    }

    public void Dispose() => Http.Dispose();
}
