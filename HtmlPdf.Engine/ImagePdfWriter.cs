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

namespace HtmlPdf.Engine;

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using iText.IO.Image;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Element;
using iText.Svg.Converter;
using PdfPageSize = iText.Kernel.Geom.PageSize;

/// <summary>
///   Writes images into a PDF document, one image per page. Images larger than the page are scaled down
///   to fit; smaller images keep their size. Each image is centered horizontally at the top of its page.
/// </summary>
/// <remarks>
///   The document is written to a temporary file next to the destination, and moved into place only by
///   <see cref="Commit"/>. Disposing the writer without committing deletes the temporary file.
/// </remarks>
public sealed class ImagePdfWriter : IDisposable
{
    // Raster images are sized like CSS pixels (96 per inch), as the HTML-based converter used to do.
    private const float PointsPerPixel = 0.75f;

    private readonly string _destinationPath;
    private readonly string _temporaryPath;
    private readonly PdfPageSize _pageSize;
    private readonly FileStream _stream;

    // Closing these writes the document out. An uncommitted document is discarded by closing _stream instead.
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Closed by Commit; discarded via _stream.")]
    private readonly PdfDocument _pdf;

    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Closed by Commit; discarded via _stream.")]
    private readonly Document _document;
    private bool _closed;
    private bool _committed;

    /// <param name="destinationPath">The PDF file to create.</param>
    /// <param name="pageWidth">Page width in points.</param>
    /// <param name="pageHeight">Page height in points.</param>
    /// <param name="title">Document title, or <see langword="null"/> for none.</param>
    /// <exception cref="IOException">The temporary file cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The destination directory is not writable.</exception>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The PdfDocument owns the PdfWriter.")]
    public ImagePdfWriter(string destinationPath, float pageWidth, float pageHeight, string? title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageHeight);

        _destinationPath = Path.GetFullPath(destinationPath);
        string directory = Path.GetDirectoryName(_destinationPath)
            ?? throw new ArgumentException("The destination must be a file path.", nameof(destinationPath));
        _temporaryPath = Path.Combine(directory, Path.GetFileName(_destinationPath) + "." + Path.GetRandomFileName() + ".tmp");
        _pageSize = new PdfPageSize(pageWidth, pageHeight);

        _stream = new FileStream(_temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024);
        try
        {
            _pdf = new PdfDocument(new PdfWriter(_stream));
            _document = new Document(_pdf, _pageSize);
            _document.SetMargins(0, 0, 0, 0);
            if (!string.IsNullOrEmpty(title))
            {
                _pdf.GetDocumentInfo().SetTitle(title);
            }
        }
        catch
        {
            Discard();
            throw;
        }
    }

    /// <summary>Adds <paramref name="imagePath"/> on a new page.</summary>
    /// <exception cref="InvalidDataException">The file is not a supported image, or is corrupt.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public void AddImage(string imagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        ObjectDisposedException.ThrowIf(_closed, this);

        byte[] data = File.ReadAllBytes(imagePath);
        try
        {
            AddImage(imagePath, data);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or InvalidDataException))
        {
            // Image decoders throw a wide range of exception types for malformed input.
            throw new InvalidDataException($"'{imagePath}' is not a supported image or is corrupt: {ex.Message}", ex);
        }
    }

    /// <summary>Finishes the document and moves it to the destination path.</summary>
    /// <param name="overwrite">Whether to replace an existing destination file.</param>
    /// <exception cref="IOException">The destination exists and <paramref name="overwrite"/> is <see langword="false"/>, or the document cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The destination cannot be written.</exception>
    public void Commit(bool overwrite)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (_pdf.GetNumberOfPages() == 0)
        {
            throw new InvalidOperationException("The document has no pages.");
        }

        _closed = true;
        try
        {
            _document.Close();
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OutOfMemoryException))
        {
            throw new IOException($"The PDF document could not be written: {ex.Message}", ex);
        }

        File.Move(_temporaryPath, _destinationPath, overwrite);
        _committed = true;
    }

    public void Dispose()
    {
        _closed = true;
        if (!_committed)
        {
            Discard();
        }
    }

    private void AddImage(string imagePath, byte[] data)
    {
        Image image;
        float pointsPerUnit;
        if (ImageDataFactory.IsSupportedType(data))
        {
            image = new Image(ImageDataFactory.Create(data));
            pointsPerUnit = PointsPerPixel;
        }
        else if (string.Equals(Path.GetExtension(imagePath), ".svg", StringComparison.OrdinalIgnoreCase))
        {
            using var svg = new MemoryStream(data, writable: false);
            image = SvgConverter.ConvertToImage(svg, _pdf);
            pointsPerUnit = 1; // the converter already measures the drawing in points
        }
        else
        {
            throw new InvalidDataException($"'{imagePath}' is not in a supported image format.");
        }

        float naturalWidth = image.GetImageWidth() * pointsPerUnit;
        float naturalHeight = image.GetImageHeight() * pointsPerUnit;
        if (!(naturalWidth > 0 && naturalHeight > 0))
        {
            throw new InvalidDataException($"'{imagePath}' has no size.");
        }

        float pageWidth = _pageSize.GetWidth();
        float pageHeight = _pageSize.GetHeight();
        float scale = Math.Min(1f, Math.Min(pageWidth / naturalWidth, pageHeight / naturalHeight));
        float width = Math.Min(naturalWidth * scale, pageWidth);
        float height = Math.Min(naturalHeight * scale, pageHeight);

        PdfPage page = _pdf.AddNewPage(_pageSize);
        image.ScaleAbsolute(width, height);
        image.SetFixedPosition(_pdf.GetPageNumber(page), (pageWidth - width) / 2, pageHeight - height);
        _document.Add(image);
    }

    private void Discard()
    {
        _stream.Dispose();
        try
        {
            File.Delete(_temporaryPath);
        }
        catch (IOException)
        {
            // Best effort: the file is in a temporary location and its name is unique.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort, as above.
        }
    }
}
