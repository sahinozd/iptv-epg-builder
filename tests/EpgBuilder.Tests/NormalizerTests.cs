using EpgBuilder.Matching;
using EpgBuilder.Xmltv;

namespace EpgBuilder.Tests;

public class NormalizerTests
{
    [Theory]
    [InlineData("NL: ZIGGO SPORT 4 ᵁᴸᵀᴿᴬ ᴿᴬᵂ", "ziggosport4")]
    [InlineData("NL: ZIGGO SPORT 4 HD", "ziggosport4")]
    [InlineData("UK: SKY SPORTS ACTION ᵁᴸᵀᴿᴬ ᴿᴬᵂ", "skysportsaction")]
    [InlineData("T2: RTV RIJNSTREEK ᴿᴬᵂ", "rtvrijnstreek")]
    [InlineData("PLAY+: ESPN 4 ᴴᴰ", "espn4")]
    [InlineData("UK: BBC ONE ᴴᴰ/ᴿᴬᵂ", "bbc1")]
    [InlineData("DE: Das Erste (1080P)", "daserste")]
    [InlineData("ES: TELEFÓNICA ᴿᴬᵂ", "telefonica")]
    [InlineData("FR: CANAL+ SPORT 360 ⱽᴵᴾ", "canalplussport360")]
    [InlineData(":Viaplay NL  50", "viaplaynl50")]
    [InlineData("AT&T: TIKTOK", "tiktok")]
    public void Normalizes_provider_names(string raw, string expected) =>
        Assert.Equal(expected, NameNormalizer.Normalize(raw).Compact);

    [Theory]
    [InlineData("BBC.One.HD.uk", "bbc1")]
    [InlineData("ZiggoSport4.nl", "ziggosport4")]
    [InlineData("Sky.Sports.Action.HD.uk", "skysportsaction")]
    [InlineData("SkySportsAction.uk", "skysportsaction")]
    [InlineData("bbc1.uk", "bbc1")]
    [InlineData("100%.NL.TV.nl", "100nltv")]
    public void Normalizes_channel_ids(string id, string expected) =>
        Assert.Equal(expected, NameNormalizer.FromChannelId(id).Compact);

    [Fact]
    public void Alt_key_drops_filler_words() =>
        Assert.Equal("rtl4", NameNormalizer.Normalize("RTL 4 TV", stripPrefix: false).AltCompact);

    [Fact]
    public void Country_suffix_from_id()
    {
        Assert.Equal("uk", NameNormalizer.CountryFromChannelId("bbc1.uk"));
        Assert.Equal("uk", NameNormalizer.CountryFromChannelId("Something.gb"));
        Assert.Null(NameNormalizer.CountryFromChannelId("39.espn"));
    }

    [Theory]
    [InlineData("NL| CANAL+ ONLINE SPORT ᴿᴬᵂ", "nl")]
    [InlineData("AR| SAUDI 4K ▶ السعودية", "sa")]
    [InlineData("AR| ARGENTINA ᴿᴬᵂ", "ar")]
    [InlineData("MA| MALTA ᴴᴰ", "mt")]
    [InlineData("MA| MALAYSIA", "my")]
    [InlineData("LA| COLOMBIA", "co")]
    [InlineData("SR| SERBIA ᴴᴰ/ᴿᴬᵂ", "rs")]
    [InlineData("ASIA| UK", "uk")]
    public void Resolves_country(string category, string expected)
    {
        var (label, countries) = CountryResolver.Resolve(category);
        Assert.Equal(expected, label);
        Assert.Contains(expected, countries);
    }

    [Fact]
    public void Unknown_prefix_gives_no_country()
    {
        var (_, countries) = CountryResolver.Resolve("8K| SPORT ON AIR ⁸ᴷ");
        Assert.Empty(countries);
    }

    [Fact]
    public void Fuzzy_requires_equal_numbers()
    {
        var a = NameNormalizer.Normalize("UK: SKY SPORTS 1");
        var b = NameNormalizer.Normalize("Sky Sports 2", stripPrefix: false);
        Assert.Equal(0, Matcher.Score(a, b));
        var plus1 = NameNormalizer.Normalize("Sky Cinema +1", stripPrefix: false);
        Assert.Equal(0, Matcher.Score(NameNormalizer.Normalize("Sky Cinema", stripPrefix: false), plus1));
    }

    [Fact]
    public void Fuzzy_scores_small_spelling_differences_high()
    {
        var a = NameNormalizer.Normalize("NL: DISCOVERY CHANEL");
        var b = NameNormalizer.Normalize("Discovery Channel", stripPrefix: false);
        Assert.True(Matcher.Score(a, b) >= 90);
    }

    [Theory]
    [InlineData("UK: SKY SPORTS 1", "Sky Sport F1")]      // f1 is not 1
    [InlineData("IR: GEM Comedy", "GET Comedy")]          // short word changed
    [InlineData("FR: Canal+ CAN HD", "CANAL+ UHD")]       // extra word is not a truncation
    [InlineData("NL: Een", "NL: 1")]                      // Dutch "een" is not a number
    public void Fuzzy_rejects_known_false_matches(string stream, string source) =>
        Assert.True(Matcher.Score(NameNormalizer.Normalize(stream), NameNormalizer.Normalize(source)) < 90);

    [Theory]
    [InlineData("DE: E! ENTERTAINM HEVC", "E! Entertainment")]
    [InlineData("AR: Masr Quran Kareem", "Misr Quran Kareem")]
    [InlineData("BH: RTV VOGOSCA ⱽᴵᴾ ᴿᴬᵂ", "TV Vogošća HD")]
    [InlineData("US: NBC SPORTS CALIFORNIA (D) ᴿᴬᵂ", "NBC Sports California HD")]
    public void Fuzzy_accepts_real_variants(string stream, string source) =>
        Assert.True(Matcher.Score(NameNormalizer.Normalize(stream), NameNormalizer.Normalize(source)) >= 90);

    [Fact]
    public void Lowercase_ids_keep_short_codes_together() =>
        Assert.Equal("f1", NameNormalizer.FromChannelId("SkySportsF1.uk").Digits);

    [Theory]
    [InlineData("20261125060000 +0100", 1795582800)]
    [InlineData("20261125050000 +0000", 1795582800)]
    [InlineData("20261125050000", 1795582800)]
    [InlineData("202611250500 +0000", 1795582800)]
    public void Parses_xmltv_time(string s, long expected)
    {
        Assert.True(Xmltv.Xmltv.TryParseTime(s, out var unix));
        Assert.Equal(expected, unix);
    }

    [Fact]
    public void Formats_xmltv_time_in_utc() =>
        Assert.Equal("20261125050000 +0000", Xmltv.Xmltv.FormatTime(1795582800));
}
