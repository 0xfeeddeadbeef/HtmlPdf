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

namespace HtmlPdf;

using System;

internal static class PageDimensions
{
    /// <summary>Returns the page width and height in points (1/72 inch), rounded to whole points.</summary>
    internal static (float Width, float Height) Get(PageSize size, PageOrientation orientation)
    {
        (float width, float height) = size switch
        {
            PageSize.A5 => (420f, 595f),        // 148 × 210 mm
            PageSize.A4 => (595f, 842f),        // 210 × 297 mm
            PageSize.A3 => (842f, 1191f),       // 297 × 420 mm
            PageSize.B5 => (499f, 708f),        // 176 × 250 mm
            PageSize.B4 => (709f, 1001f),       // 250 × 353 mm
            PageSize.JISB5 => (516f, 729f),     // 182 × 257 mm
            PageSize.JISB4 => (729f, 1032f),    // 257 × 364 mm
            PageSize.Letter => (612f, 792f),    // 8.5 × 11 in
            PageSize.Legal => (612f, 1008f),    // 8.5 × 14 in
            PageSize.Ledger => (792f, 1224f),   // 11 × 17 in
            _ => throw new ArgumentOutOfRangeException(nameof(size), size, message: null),
        };

        return orientation switch
        {
            PageOrientation.Portrait => (width, height),
            PageOrientation.Landscape => (height, width),
            _ => throw new ArgumentOutOfRangeException(nameof(orientation), orientation, message: null),
        };
    }
}
