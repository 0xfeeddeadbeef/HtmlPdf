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

namespace HtmlPdf.Testing;

using System.Collections.Generic;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Xobject;

internal sealed record PdfInfo(int PageCount, string? Title, IReadOnlyList<PdfPageInfo> Pages);

internal sealed record PdfPageInfo(float Width, float Height, IReadOnlyList<PdfImageInfo> Images, int PathCount);

/// <summary>Placement of a raster image on a page, in points, plus its intrinsic size in pixels.</summary>
internal sealed record PdfImageInfo(float X, float Y, float Width, float Height, float PixelWidth, float PixelHeight);

internal static class PdfInspector
{
    public static PdfInfo Inspect(string path)
    {
        using var reader = new PdfReader(path);
        using var pdf = new PdfDocument(reader);

        int pageCount = pdf.GetNumberOfPages();
        var pages = new List<PdfPageInfo>(pageCount);
        for (int i = 1; i <= pageCount; i++)
        {
            PdfPage page = pdf.GetPage(i);
            Rectangle mediaBox = page.GetMediaBox();
            var listener = new RenderListener();
            new PdfCanvasProcessor(listener).ProcessPageContent(page);
            pages.Add(new PdfPageInfo(mediaBox.GetWidth(), mediaBox.GetHeight(), listener.Images, listener.PathCount));
        }

        return new PdfInfo(pageCount, pdf.GetDocumentInfo().GetTitle(), pages);
    }

    private sealed class RenderListener : IEventListener
    {
        public List<PdfImageInfo> Images { get; } = [];

        public int PathCount { get; private set; }

        public void EventOccurred(IEventData data, EventType type)
        {
            if (data is ImageRenderInfo image)
            {
                Matrix ctm = image.GetImageCtm();
                float x = ctm.Get(Matrix.I31);
                float y = ctm.Get(Matrix.I32);
                float width = ctm.Get(Matrix.I11);
                float height = ctm.Get(Matrix.I22);
                if (width < 0)
                {
                    x += width;
                    width = -width;
                }

                if (height < 0)
                {
                    y += height;
                    height = -height;
                }

                PdfImageXObject xobject = image.GetImage();
                Images.Add(new PdfImageInfo(x, y, width, height, xobject.GetWidth(), xobject.GetHeight()));
            }
            else if (type == EventType.RENDER_PATH)
            {
                PathCount++;
            }
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_IMAGE, EventType.RENDER_PATH];
    }
}
