using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class EngineerRepositoryTests : TempFileTest
{
    [Fact]
    public void Load_ParsesNames_SkippingBlanksAndComments()
    {
        var path = TempPath(".txt");
        File.WriteAllLines(path, ["# sample data", "", "John Smith", "   ", "Jane Doe"]);

        Assert.Equal(["John Smith", "Jane Doe"], EngineerRepository.Load(path));
    }

    [Fact]
    public void Load_DeduplicatesExactDuplicateNames()
    {
        var path = TempPath(".txt");
        File.WriteAllLines(path, ["Jane Doe", "Jane Doe"]);

        Assert.Equal("Jane Doe", Assert.Single(EngineerRepository.Load(path)));
    }

    [Fact]
    public void Load_MissingFile_ThrowsFileNotFoundException()
    {
        Assert.Throws<FileNotFoundException>(() => EngineerRepository.Load(TempPath(".txt")));
    }

    [Fact]
    public void Load_WorksWhileTheFileIsOpenInAnotherProgram()
    {
        var path = TempPath(".txt");
        File.WriteAllLines(path, ["Jane Doe"]);

        using var editor = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        Assert.Equal("Jane Doe", Assert.Single(EngineerRepository.Load(path)));
    }
}
