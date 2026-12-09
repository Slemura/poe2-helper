using System.Text.RegularExpressions;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Architecture;

public partial class TextTests
{
    private static readonly PhraseKey[] Composite = [PhraseKey.Literal, PhraseKey.Joined, PhraseKey.Lines, PhraseKey.PageName, PhraseKey.AttributeSet];

    [Fact]
    public void EveryPhraseHasText()
    {
        var missing = Enum.GetValues<PhraseKey>().Except(Composite).Where(k =>
        {
            try { return PhraseText.Template(k.ToString()).Length == 0; }
            catch (System.Resources.MissingManifestResourceException) { return true; }
        }).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void EveryComboCurrencyAndStatusHasText()
    {
        Assert.All(CraftCombos.Currencies, c =>
        {
            Assert.NotEmpty(PhraseText.Template($"ComboCurrency_{c}"));
            Assert.NotEmpty(PhraseText.Template($"ComboCurrencyHint_{c}"));
        });
        Assert.All(Enum.GetValues<ComboStatus>(), s => Assert.NotEqual(s.ToString(), s.Text()));
    }

    [Fact]
    public void EveryPageHasAName() =>
        Assert.All(ModPages.All, p => Assert.Matches("^[А-Яа-яЁё][^_]*$", p.Label.Text()));

    [Fact]
    public void DomainCodeHasNoRussianText()
    {
        var root = Path.Combine(CorpusFactAttribute.RepositoryRoot(), "src", "PoeHelper.Domain");
        var found = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: Path.GetRelativePath(root, f), Line: i + 1, Text: line)))
            .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && RussianLiteral().IsMatch(x.Text) && !x.Text.Contains("KeyboardLayout", StringComparison.Ordinal))
            .Select(x => $"{x.File}:{x.Line}")
            .ToList();

        Assert.Empty(found);
    }

    [GeneratedRegex("\"[^\"]*[А-Яа-яЁё][^\"]*\"")]
    private static partial Regex RussianLiteral();
}
