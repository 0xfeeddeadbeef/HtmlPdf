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
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using HtmlPdf.Engine;
using Microsoft.PowerShell.Commands;

#pragma warning disable IDE0046

[Cmdlet(VerbsData.Out, "Pdf",
    DefaultParameterSetName = PathParameterSet,
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.Low,
    RemotingCapability = RemotingCapability.None)]
[OutputType(typeof(FileInfo))]
public sealed class OutPdfCommand : PSCmdlet
{
    // -Page and -LiteralPage are in separate parameter sets: otherwise a piped FileInfo would bind to
    // both, to -LiteralPage through its PSPath property and to -Page converted to a string.
    private const string PathParameterSet = "Path";
    private const string PathLiteralPageParameterSet = "PathLiteralPage";
    private const string LiteralPathParameterSet = "LiteralPath";
    private const string LiteralPathLiteralPageParameterSet = "LiteralPathLiteralPage";

    private readonly List<(string Value, bool IsLiteral)> _pages = [with(capacity: 16)];

    [Parameter(Mandatory = true, Position = 0, ParameterSetName = PathParameterSet)]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = PathLiteralPageParameterSet)]
    [ValidateNotNullOrEmpty]
    [SupportsWildcards]
    public string Path { get; set; } = null!;

    [Parameter(Mandatory = true, ParameterSetName = LiteralPathParameterSet)]
    [Parameter(Mandatory = true, ParameterSetName = LiteralPathLiteralPageParameterSet)]
    [ValidateNotNullOrEmpty]
    public string LiteralPath { get; set; } = null!;

    [Parameter(ValueFromPipeline = true, ParameterSetName = PathParameterSet)]
    [Parameter(ValueFromPipeline = true, ParameterSetName = LiteralPathParameterSet)]
    [ValidateNotNullOrEmpty]
    [SupportsWildcards]
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "PowerShell")]
    public string[]? Page { get; set; }

    // Piped FileInfo objects bind here through their PSPath property, rather than being converted to
    // strings for -Page, which loses the directory on Windows PowerShell.
    [Parameter(Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = PathLiteralPageParameterSet)]
    [Parameter(Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = LiteralPathLiteralPageParameterSet)]
    [Alias("PSPath")]
    [ValidateNotNullOrEmpty]
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "PowerShell")]
    public string[]? LiteralPage { get; set; }

    [Parameter(Position = 1)]
    [ValidateNotNull]
    public string? Title { get; set; }

    [Parameter(Position = 2)]
    [PSDefaultValue(Value = PageSize.A4)]
    public PageSize Size { get; set; } = PageSize.A4;

    [Parameter(Position = 3)]
    [PSDefaultValue(Value = PageOrientation.Portrait)]
    public PageOrientation Orientation { get; set; } = PageOrientation.Portrait;

    [Parameter]
    public SwitchParameter Force { get; set; }

    [Parameter]
    public SwitchParameter PassThru { get; set; }

    protected override void BeginProcessing()
    {
        if (Page is null && LiteralPage is null)
        {
            return;
        }

        // PowerShell cannot bind piped pages once pages are given on the command line. It would only
        // report each piped object separately, and the PDF would be created without them.
        if (MyInvocation.ExpectingInput)
        {
            throw TerminatingError(
                new PSArgumentException("Pages can be given either on the command line or through the pipeline, but not both."),
                "PagesFromCommandLineAndPipeline",
                ErrorCategory.InvalidArgument,
                targetObject: null);
        }

        AddPages(Page, isLiteral: false);
        AddPages(LiteralPage, isLiteral: true);
    }

    protected override void ProcessRecord()
    {
        if (MyInvocation.ExpectingInput)
        {
            AddPages(Page, isLiteral: false);
            AddPages(LiteralPage, isLiteral: true);
        }
    }

    protected override void EndProcessing()
    {
        if (_pages.Count == 0)
        {
            throw TerminatingError(
                new PSArgumentException("No pages were specified. Use -Page or -LiteralPage, or pipe image files to Out-Pdf."),
                "NoPagesSpecified",
                ErrorCategory.InvalidArgument,
                targetObject: null);
        }

        string outputPath = ResolveOutputPath();
        List<string> pages = ResolvePages();

        if (pages.Exists(page => string.Equals(page, outputPath, StringComparison.OrdinalIgnoreCase)))
        {
            throw TerminatingError(
                new PSArgumentException(Format("The output file '{0}' is also one of the pages.", outputPath)),
                "OutputIsInput",
                ErrorCategory.InvalidArgument,
                outputPath);
        }

        if (File.Exists(outputPath) && !Force)
        {
            throw TerminatingError(
                new IOException(Format("The file '{0}' already exists. Use -Force to overwrite it.", outputPath)),
                "OutputFileExists",
                ErrorCategory.ResourceExists,
                outputPath);
        }

        if (!ShouldProcess(outputPath, Format("Create PDF from {0} image(s)", pages.Count)))
        {
            return;
        }

        WritePdf(outputPath, pages);

        if (PassThru)
        {
            WriteObject(new FileInfo(outputPath));
        }
    }

    private static string Format(string format, object? argument) =>
        string.Format(CultureInfo.InvariantCulture, format, argument);

    private static bool IsFileSystem(ProviderInfo provider) =>
        provider.ImplementingType == typeof(FileSystemProvider);

    private static bool IsPathError(Exception exception) =>
        exception is SessionStateException or ArgumentException or NotSupportedException or PSInvalidOperationException;

    private void AddPages(string[]? values, bool isLiteral)
    {
        if (values is not null)
        {
            foreach (string value in values)
            {
                _pages.Add((value, isLiteral));
            }
        }
    }

    private string ResolveOutputPath()
    {
        bool isLiteral = ParameterSetName is LiteralPathParameterSet or LiteralPathLiteralPageParameterSet;
        string input = isLiteral ? LiteralPath : Path;
        string path;
        ProviderInfo provider;
        int matchCount = 0;

        try
        {
            if (!isLiteral && WildcardPattern.ContainsWildcardCharacters(input))
            {
                // An existing file that matches is the target; otherwise the text names a new file.
                Collection<string> matches = GetMatchingPaths(input, out ProviderInfo? matchProvider);
                matchCount = matches.Count;
                if (matchCount == 1)
                {
                    path = matches[0];
                    provider = matchProvider!;
                }
                else
                {
                    path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(WildcardPattern.Unescape(input), out provider, out _);
                }
            }
            else
            {
                path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(isLiteral ? input : WildcardPattern.Unescape(input), out provider, out _);
            }
        }
        catch (Exception ex) when (IsPathError(ex))
        {
            throw TerminatingError(ex, "OutputPathInvalid", ErrorCategory.InvalidArgument, input);
        }

        if (matchCount > 1)
        {
            throw TerminatingError(
                new PSArgumentException(Format("The path '{0}' matches more than one file. Use -LiteralPath to name the output file exactly.", input)),
                "OutputPathAmbiguous",
                ErrorCategory.InvalidArgument,
                input);
        }

        if (!IsFileSystem(provider))
        {
            throw TerminatingError(
                new PSArgumentException(Format("The path '{0}' is not a file system path.", input)),
                "OutputNotFileSystemPath",
                ErrorCategory.InvalidArgument,
                input);
        }

        if (Directory.Exists(path))
        {
            throw TerminatingError(
                new PSArgumentException(Format("The path '{0}' is a directory. Specify a file name.", path)),
                "OutputPathIsDirectory",
                ErrorCategory.InvalidArgument,
                input);
        }

        string? directory = System.IO.Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            throw TerminatingError(
                new DirectoryNotFoundException(Format("The directory '{0}' does not exist.", directory)),
                "OutputDirectoryNotFound",
                ErrorCategory.ObjectNotFound,
                input);
        }

        return path;
    }

    private Collection<string> GetMatchingPaths(string pattern, out ProviderInfo? provider)
    {
        try
        {
            return GetResolvedProviderPathFromPSPath(pattern, out provider);
        }
        catch (ItemNotFoundException)
        {
            provider = null;
            return [];
        }
    }

    // Writes one non-terminating error per page that cannot be used, then fails if there were any.
    private List<string> ResolvePages()
    {
        var resolved = new List<string>(_pages.Count);
        int errorCount = 0;
        foreach ((string value, bool isLiteral) in _pages)
        {
            ErrorRecord? error = isLiteral ? ResolveLiteralPage(value, resolved) : ResolvePagePattern(value, resolved);
            if (error is not null)
            {
                WriteError(error);
                errorCount++;
            }
        }

        if (errorCount > 0)
        {
            throw TerminatingError(
                new PSArgumentException(Format("{0} page(s) could not be found or used. The PDF was not created.", errorCount)),
                "PageResolutionFailed",
                ErrorCategory.InvalidArgument,
                targetObject: null);
        }

        return resolved;
    }

    private ErrorRecord? ResolveLiteralPage(string value, List<string> resolved)
    {
        string path;
        ProviderInfo provider;
        try
        {
            path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(value, out provider, out _);
        }
        catch (Exception ex) when (IsPathError(ex))
        {
            return new ErrorRecord(ex, "InvalidPagePath", ErrorCategory.InvalidArgument, value);
        }

        if (!IsFileSystem(provider))
        {
            return NotFileSystemPage(value);
        }

        if (File.Exists(path))
        {
            resolved.Add(path);
            return null;
        }

        return Directory.Exists(path) ? DirectoryPage(value) : PageNotFound(value, Format("Cannot find page '{0}' because it does not exist.", value));
    }

    // Wildcard matches that are directories are skipped; a pattern must match at least one file.
    private ErrorRecord? ResolvePagePattern(string value, List<string> resolved)
    {
        Collection<PathInfo> items;
        try
        {
            items = SessionState.Path.GetResolvedPSPathFromPSPath(value);
        }
        catch (Exception ex) when (ex is ItemNotFoundException or DriveNotFoundException or ProviderNotFoundException)
        {
            return new ErrorRecord(ex, "PageNotFound", ErrorCategory.ObjectNotFound, value);
        }
        catch (Exception ex) when (IsPathError(ex))
        {
            return new ErrorRecord(ex, "InvalidPagePath", ErrorCategory.InvalidArgument, value);
        }

        bool isPattern = WildcardPattern.ContainsWildcardCharacters(value);
        int fileCount = 0;
        foreach (PathInfo item in items)
        {
            if (!IsFileSystem(item.Provider))
            {
                return NotFileSystemPage(value);
            }

            if (File.Exists(item.ProviderPath))
            {
                resolved.Add(item.ProviderPath);
                fileCount++;
            }
            else if (!isPattern)
            {
                return Directory.Exists(item.ProviderPath) ? DirectoryPage(value) : PageNotFound(value, Format("Cannot find page '{0}'.", value));
            }
        }

        return fileCount == 0 ? PageNotFound(value, Format("No files match '{0}'.", value)) : null;
    }

    private static ErrorRecord PageNotFound(string page, string message) =>
        new(new ItemNotFoundException(message), "PageNotFound", ErrorCategory.ObjectNotFound, page);

    private static ErrorRecord DirectoryPage(string page) =>
        new(new PSArgumentException(Format("The page '{0}' is a directory.", page)), "PageIsDirectory", ErrorCategory.InvalidArgument, page);

    private static ErrorRecord NotFileSystemPage(string page) =>
        new(new PSArgumentException(Format("The page '{0}' is not a file system path.", page)), "PageNotFileSystemPath", ErrorCategory.InvalidArgument, page);

    private void WritePdf(string outputPath, List<string> pages)
    {
        (float width, float height) = PageDimensions.Get(Size, Orientation);

        ImagePdfWriter writer;
        try
        {
            writer = new ImagePdfWriter(outputPath, width, height, Title);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw WriteFailure(ex, outputPath);
        }

        using (writer)
        {
            ErrorCategory? failure = null;
            int failureCount = 0;
            foreach (string page in pages)
            {
                if (Stopping)
                {
                    throw new PipelineStoppedException();
                }

                ErrorRecord? error = AddPage(writer, page);
                if (error is not null)
                {
                    WriteError(error);
                    failure ??= error.CategoryInfo.Category;
                    failureCount++;
                }
            }

            if (failure is { } category)
            {
                throw TerminatingError(
                    new PSInvalidOperationException(Format("{0} page(s) could not be converted. The PDF was not created.", failureCount)),
                    "ConversionFailed",
                    category,
                    targetObject: null);
            }

            if (Stopping)
            {
                throw new PipelineStoppedException();
            }

            try
            {
                writer.Commit(overwrite: Force);
            }
            catch (IOException ex) when (!Force && File.Exists(outputPath))
            {
                throw TerminatingError(ex, "OutputFileExists", ErrorCategory.ResourceExists, outputPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw WriteFailure(ex, outputPath);
            }
        }
    }

    private static ErrorRecord? AddPage(ImagePdfWriter writer, string page)
    {
        try
        {
            writer.AddImage(page);
            return null;
        }
        catch (InvalidDataException ex)
        {
            return new ErrorRecord(ex, "InvalidImage", ErrorCategory.InvalidData, page);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ErrorRecord(ex, "PageAccessDenied", ErrorCategory.PermissionDenied, page);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new ErrorRecord(ex, "PageNotFound", ErrorCategory.ObjectNotFound, page);
        }
        catch (IOException ex)
        {
            return new ErrorRecord(ex, "PageReadError", ErrorCategory.ReadError, page);
        }
    }

    private Exception WriteFailure(Exception exception, string outputPath) =>
        exception is UnauthorizedAccessException
            ? TerminatingError(exception, "OutputAccessDenied", ErrorCategory.PermissionDenied, outputPath)
            : TerminatingError(exception, "OutputWriteError", ErrorCategory.WriteError, outputPath);

    // ThrowTerminatingError always throws. Callers write "throw TerminatingError(...)" so that the
    // compiler knows that control does not continue, too.
    private Exception TerminatingError(Exception exception, string errorId, ErrorCategory category, object? targetObject)
    {
        ThrowTerminatingError(new ErrorRecord(exception, errorId, category, targetObject));
        return exception;
    }
}
