/*
 * Copyright ⓒ 2026 George Chakhidze
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU Affero General Public License for more details.
 *
 * You should have received a copy of the GNU Affero General Public License
 * along with this program.  If not, see <https://www.gnu.org/licenses/>.
 */

namespace HtmlPdf.Engine.Tests;

using System;
using System.IO;
using HtmlPdf.Testing;
using Xunit;

public sealed class ImagePdfWriterTests : IDisposable
{
    private const float A4Width = 595;
    private const float A4Height = 842;

    private readonly string _directory = Directory.CreateTempSubdirectory("HtmlPdf.Engine.Tests-").FullName;

    public static TheoryData<string, byte[]> InvalidImages => new()
    {
        { "text.png", "This is a text file, not an image."u8.ToArray() },
        { "broken.png", TestImages.BrokenPng },
        { "broken.jpg", TestImages.BrokenJpeg },
        { "empty.png", [] },
    };

    private string DestinationPath => Path.Combine(_directory, "out.pdf");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void EachImageGetsAPageOfItsOwn()
    {
        string small = CreatePng("small.png", 400, 200);
        string tall = CreatePng("tall.png", 400, 2000);

        PdfInfo info = PdfInspector.Inspect(Write([small, tall, small]));

        Assert.Equal(3, info.PageCount);
        Assert.All(info.Pages, page => Assert.Single(page.Images));
    }

    [Theory]
    [InlineData(400, 2000, A4Width, A4Height)]   // taller than the page
    [InlineData(4000, 300, A4Width, A4Height)]   // wider than the page
    [InlineData(1170, 2532, A4Width, A4Height)]  // phone screenshot
    [InlineData(1240, 1754, 612, 792)]           // A4 scan on a Letter page
    [InlineData(1240, 1754, A4Height, A4Width)]  // A4 scan on a landscape A4 page
    public void LargeImagesAreScaledDownToFitThePage(int pixelWidth, int pixelHeight, float pageWidth, float pageHeight)
    {
        string image = CreatePng("large.png", pixelWidth, pixelHeight);

        PdfPageInfo page = Assert.Single(PdfInspector.Inspect(Write([image], pageWidth, pageHeight)).Pages);

        Assert.Equal(pageWidth, page.Width, 0.01);
        Assert.Equal(pageHeight, page.Height, 0.01);
        PdfImageInfo placed = Assert.Single(page.Images);

        // Content streams store coordinates rounded to two decimals.
        const double rounding = 0.02;
        Assert.InRange(placed.X, -rounding, pageWidth - placed.Width + rounding);
        Assert.InRange(placed.Y, -rounding, pageHeight - placed.Height + rounding);
        Assert.True(
            Math.Abs(placed.Width - pageWidth) < 0.5 || Math.Abs(placed.Height - pageHeight) < 0.5,
            $"A {placed.Width} x {placed.Height} pt image does not fill a {pageWidth} x {pageHeight} pt page in either direction.");
        Assert.Equal((double)pixelWidth / pixelHeight, placed.Width / placed.Height, 0.01);
    }

    [Fact]
    public void SmallImagesKeepTheirSizeAndAreCenteredAtTheTop()
    {
        string image = CreatePng("small.png", 400, 200);

        PdfImageInfo placed = Assert.Single(Assert.Single(PdfInspector.Inspect(Write([image])).Pages).Images);

        // 0.75 pt per pixel, like CSS pixels.
        Assert.Equal(300, placed.Width, 0.01);
        Assert.Equal(150, placed.Height, 0.01);
        Assert.Equal((A4Width - 300) / 2, placed.X, 0.01);
        Assert.Equal(A4Height - 150, placed.Y, 0.01);
    }

    [Fact]
    public void TitleIsStoredVerbatim()
    {
        const string title = "A & B </title><img src=\"x.png\"/> %%SIZE%%";

        PdfInfo info = PdfInspector.Inspect(Write([CreatePng("small.png", 40, 20)], title: title));

        Assert.Equal(title, info.Title);
    }

    [Fact]
    public void SvgImagesAreDrawnAsVectorGraphics()
    {
        string svg = Path.Combine(_directory, "drawing.svg");
        File.WriteAllText(svg, """<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100"><rect width="200" height="100" fill="red"/></svg>""");

        PdfPageInfo page = Assert.Single(PdfInspector.Inspect(Write([svg])).Pages);

        Assert.Empty(page.Images);
        Assert.True(page.PathCount > 0, "The SVG drawing was not rendered.");
    }

    [Theory]
    [MemberData(nameof(InvalidImages))]
    public void InvalidImagesAreRejected(string fileName, byte[] content)
    {
        string path = Path.Combine(_directory, fileName);
        File.WriteAllBytes(path, content);
        using var writer = new ImagePdfWriter(DestinationPath, A4Width, A4Height, title: null);

        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => writer.AddImage(path));

        Assert.Contains(path, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingImagesAreReportedAsMissingFiles()
    {
        using var writer = new ImagePdfWriter(DestinationPath, A4Width, A4Height, title: null);

        Assert.Throws<FileNotFoundException>(() => writer.AddImage(Path.Combine(_directory, "missing.png")));
    }

    [Fact]
    public void NothingIsLeftBehindWithoutCommit()
    {
        string image = CreatePng("small.png", 40, 20);

        using (var writer = new ImagePdfWriter(DestinationPath, A4Width, A4Height, title: null))
        {
            writer.AddImage(image);
            Assert.False(File.Exists(DestinationPath));
        }

        Assert.Equal([image], Directory.GetFiles(_directory));
    }

    [Fact]
    public void CommitDoesNotReplaceAnExistingFile()
    {
        string image = CreatePng("small.png", 40, 20);
        File.WriteAllText(DestinationPath, "original");

        using (var writer = new ImagePdfWriter(DestinationPath, A4Width, A4Height, title: null))
        {
            writer.AddImage(image);
            Assert.ThrowsAny<IOException>(() => writer.Commit(overwrite: false));
        }

        Assert.Equal("original", File.ReadAllText(DestinationPath));
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
    }

    [Fact]
    public void CommitReplacesAnExistingFileWhenAsked()
    {
        string image = CreatePng("small.png", 40, 20);
        File.WriteAllText(DestinationPath, "original");

        using (var writer = new ImagePdfWriter(DestinationPath, A4Width, A4Height, title: null))
        {
            writer.AddImage(image);
            writer.Commit(overwrite: true);
        }

        Assert.Equal(1, PdfInspector.Inspect(DestinationPath).PageCount);
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
    }

    private string CreatePng(string name, int width, int height)
    {
        string path = Path.Combine(_directory, name);
        TestImages.WritePng(path, width, height);
        return path;
    }

    private string Write(string[] images, float pageWidth = A4Width, float pageHeight = A4Height, string? title = null)
    {
        using var writer = new ImagePdfWriter(DestinationPath, pageWidth, pageHeight, title);
        foreach (string image in images)
        {
            writer.AddImage(image);
        }

        writer.Commit(overwrite: false);
        return DestinationPath;
    }
}
