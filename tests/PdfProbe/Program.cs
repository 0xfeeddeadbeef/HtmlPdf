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

using System;
using System.Globalization;
using System.Text.Json;
using HtmlPdf.Testing;

// Usage:
//   PdfProbe inspect <file.pdf>                          Writes page count, title, page sizes and image placement as JSON.
//   PdfProbe png <file.png> <width> <height> [...]       Writes one or more PNG files of the given pixel sizes.

if (args is ["inspect", string pdfPath])
{
    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    Console.WriteLine(JsonSerializer.Serialize(PdfInspector.Inspect(pdfPath), options));
    return 0;
}

if (args.Length >= 4 && args[0] == "png" && (args.Length - 1) % 3 == 0)
{
    for (int i = 1; i < args.Length; i += 3)
    {
        TestImages.WritePng(
            args[i],
            int.Parse(args[i + 1], CultureInfo.InvariantCulture),
            int.Parse(args[i + 2], CultureInfo.InvariantCulture));
    }

    return 0;
}

Console.Error.WriteLine("Usage: PdfProbe inspect <file.pdf> | PdfProbe png <file.png> <width> <height> [...]");
return 2;
