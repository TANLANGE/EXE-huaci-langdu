using HuaciLangdu.Tts;

namespace HuaciLangdu.Tests;

/// <summary>Sec-MS-GEC v2 签名与 Python 参考实现（tools/gen_token_vectors.py）逐字节比对。</summary>
public class EdgeDrmTests
{
    [Theory]
    [InlineData(0.0, "52BC7A17B50DFEC9-28C4394775C8751CD2F6859C030C06DB1489ACAB3B3A7651831FC26895177ED6")]
    [InlineData(1761354900.0, "DEFA1A32DD6938E9-2F3F669AA1FD5DA12BDB9A53EDAF1B0F8662047919C052794B35C3E160B97014")]
    [InlineData(1792889999.0, "160CDD3FF29C5043-9BFAB45F63D8FA441786F21E3667844A80784C681268CF04709EE6F19CA4A707")]
    [InlineData(1792890000.0, "F30B04474D973ECA-6B40BB1DCD076DC84FFB6CAF39E282B813D5B4558A13578D27A0E3EE3AFBBD2F")]
    [InlineData(1793000000.25, "781C1B76C9F739B3-1A772624F17530DF13FBF300637917F70D55C163861ADEC2DA70A248A0DE438A")]
    public void 令牌与Python参考实现一致(double unixSeconds, string expected)
    {
        Assert.Equal(expected, EdgeDrm.GenerateToken(unixSeconds));
    }

    [Fact]
    public void 取整到五分钟_同一窗口内令牌不变()
    {
        //1761354900 和 1761354901.5 落入同一 300 秒窗口 → 相同令牌
        Assert.Equal(EdgeDrm.GenerateToken(1761354900.0), EdgeDrm.GenerateToken(1761354901.5));
    }
}
