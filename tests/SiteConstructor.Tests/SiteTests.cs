using System.Text.Json;
using SiteConstructor.Web.Blocks;
using SiteConstructor.Web.Site;
using Xunit;

namespace SiteConstructor.Tests;

public class MiniMarkupTests
{
    [Fact]
    public void Экранирует_HTML_и_скрипты()
    {
        var html = MiniMarkup.ToHtml("<script>alert(1)</script> **жирный**");
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("<strong>жирный</strong>", html);
    }

    [Theory]
    [InlineData("javascript:alert(1)", "#")]
    [InlineData("//evil.example", "#")]
    [InlineData("/audit", "/audit")]
    [InlineData("#contact", "#contact")]
    [InlineData("https://t.me/x", "https://t.me/x")]
    [InlineData("tel:+79000000000", "tel:+79000000000")]
    public void Пропускает_только_безопасные_ссылки(string input, string expected) => Assert.Equal(expected, MiniMarkup.SafeUrl(input));

    [Fact]
    public void Ссылка_с_javascript_в_тексте_обезврежена()
    {
        var html = MiniMarkup.ToHtml("[жми](javascript:alert(1))");
        Assert.Contains("href=\"#\"", html);
    }

    [Fact]
    public void Списки_заголовки_и_врезки()
    {
        var html = MiniMarkup.ToHtml("## Заголовок\n- один\n- два\n\n1. первый\n\n> врезка\n\nабзац\nстрока");
        Assert.Contains("<h2>Заголовок</h2>", html);
        Assert.Contains("<ul><li>один</li><li>два</li></ul>", html);
        Assert.Contains("<ol><li>первый</li></ol>", html);
        Assert.Contains("<blockquote>врезка</blockquote>", html);
        Assert.Contains("<p>абзац<br>строка</p>", html);
    }

    [Fact]
    public void Акцент_в_заголовке() =>
        Assert.Equal("Аудит <em class=\"accent\">к сроку</em>", MiniMarkup.Heading("Аудит *к сроку*").Value);
}

public class LayoutTests
{
    [Fact]
    public void Встроенные_вёрстки_собираются_и_читаются_обратно()
    {
        foreach (var layout in BuiltInLayouts.All)
        {
            var package = layout.Build();
            var parsed = LayoutPackage.Parse(package.ToJson());
            Assert.Equal(package.Pages.Count, parsed.Pages.Count);
            Assert.Contains(parsed.Pages, p => p.Path == "/");
            foreach (var block in parsed.Pages.SelectMany(p => p.Blocks))
            {
                var type = BlockTypes.Find(block.Type);
                Assert.NotNull(type);
                // Настройки блока читаются в свой класс без потерь.
                var settings = type!.Deserialize(block.Data.ToJsonString());
                Assert.Equal(block.Data.ToJsonString(), JsonSerializer.SerializeToNode(settings, type.SettingsType, BlockTypes.Json)!.ToJsonString());
            }
        }
    }

    [Fact]
    public void Неизвестный_формат_отклоняется() =>
        Assert.Throws<InvalidDataException>(() => LayoutPackage.Parse("{\"format\":\"other\",\"pages\":[]}"));

    [Fact]
    public void Ссылки_на_картинки_пересчитываются()
    {
        var text = "{\"a\":\"/media/1\",\"b\":\"/media/12\",\"c\":\"/media/1/x.jpg\"}";
        var result = MediaRefs.Remap(text, new Dictionary<int, int> { [1] = 7, [12] = 30 });
        Assert.Equal("{\"a\":\"/media/7\",\"b\":\"/media/30\",\"c\":\"/media/7/x.jpg\"}", result);
    }

    [Fact]
    public void У_каждого_типа_блока_есть_поля_и_компонент()
    {
        foreach (var t in BlockTypes.List)
        {
            Assert.NotNull(Activator.CreateInstance(t.SettingsType));
            Assert.True(typeof(Microsoft.AspNetCore.Components.IComponent).IsAssignableFrom(t.ComponentType), t.Key);
        }
    }
}

public class ThemeAndTextTests
{
    [Fact]
    public void Тема_не_пропускает_мусор_в_CSS()
    {
        var css = Theme.ToCss(new ThemeSettings { Primary = "red;}</style><script>", Radius = 999 });
        Assert.DoesNotContain("<script>", css);
        Assert.Contains("--primary:#5b21b6", css);
        Assert.Contains("--radius:40px", css);
    }

    [Fact]
    public void Контраст() => Assert.True(Theme.Contrast("#000000", "#ffffff") > 20);

    [Theory]
    [InlineData("+7 (900) 000-00-00", "+79000000000")]
    [InlineData("8 900 111 22 33", "+79001112233")]
    [InlineData("9001112233", "+79001112233")]
    [InlineData("12", null)]
    public void Телефоны_в_E164(string input, string? expected) => Assert.Equal(expected, Phones.Normalize(input));

    [Theory]
    [InlineData(1, "1 минута")]
    [InlineData(4, "4 минуты")]
    [InlineData(5, "5 минут")]
    [InlineData(11, "11 минут")]
    [InlineData(22, "22 минуты")]
    public void Минуты(int n, string expected) => Assert.Equal(expected, SiteTime.Minutes(n));

    [Fact]
    public void Адрес_статьи_из_заголовка() =>
        Assert.Equal("nalog-na-imushchestvo-2026", ArticleService.Slugify("Налог на имущество — 2026!"));

    [Theory]
    [InlineData("/audit", true)]
    [InlineData("/", true)]
    [InlineData("/admin", false)]
    [InlineData("/articles/x", false)]
    [InlineData("/Audit", false)]
    public void Проверка_адреса_страницы(string path, bool ok) => Assert.Equal(ok, PageService.ValidatePath(path) is null);
}
