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
using System.IO;
using System.Reflection;
#if NET
using System.Runtime.Loader;
#else
using System.Collections.Generic;
using System.Linq;
#endif

#pragma warning disable IDE0046

/// <summary>
///   Resolves HtmlPdf.Engine and its dependencies from the module's Dependencies folder.
/// </summary>
/// <remarks>
///   <para>
///     On PowerShell 7 the engine and its dependencies are loaded into a private
///     <see cref="DependencyLoadContext"/>. Only the engine itself is handed to the default load context;
///     iText, BouncyCastle and Microsoft.Extensions.* never are, so they cannot conflict with other modules.
///   </para>
///   <para>
///     Windows PowerShell has a single AppDomain shared by all modules and ignores binding redirects in
///     module assemblies. Its <see cref="AppDomain.AssemblyResolve"/> handler serves only files shipped in
///     the Dependencies folder, never a lower version than requested, and only to the module's own assemblies.
///   </para>
/// </remarks>
internal static class DependencyResolver
{
    private static readonly string s_moduleDirectory =
        Path.GetDirectoryName(typeof(DependencyResolver).Assembly.Location)!;

    private static readonly string s_dependencyDirectory = Path.Combine(s_moduleDirectory, "Dependencies");

#if NET
    private const string EngineAssemblyName = "HtmlPdf.Engine";

    private static readonly Lazy<DependencyLoadContext> s_loadContext =
        new(() => new DependencyLoadContext(Path.Combine(s_dependencyDirectory, EngineAssemblyName + ".dll")));

    internal static void Register() => AssemblyLoadContext.Default.Resolving += OnResolving;

    internal static void Unregister() => AssemblyLoadContext.Default.Resolving -= OnResolving;

    private static Assembly? OnResolving(AssemblyLoadContext context, AssemblyName assemblyName) =>
        string.Equals(assemblyName.Name, EngineAssemblyName, StringComparison.Ordinal)
            ? s_loadContext.Value.LoadFromAssemblyName(assemblyName)
            : null;
#else
    private static readonly Lazy<Dictionary<string, (string Path, AssemblyName Name)>> s_assemblies =
        new(FindDependencies);

    internal static void Register() => AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

    internal static void Unregister() => AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;

    [SuppressMessage("Major Code Smell", "S3885:\"Assembly.Load\" should be used", Justification = "Assembly.Load cannot load from the Dependencies folder; LoadFrom also lets the CLR find further dependencies there.")]
    private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
    {
        var requested = new AssemblyName(args.Name);
        if (requested.Name is null || !s_assemblies.Value.TryGetValue(requested.Name, out var candidate))
        {
            return null;
        }

        if (args.RequestingAssembly is { } requester && !IsModuleAssembly(requester))
        {
            return null;
        }

        if (requested.Version is not null && candidate.Name.Version < requested.Version)
        {
            return null;
        }

        byte[]? requestedToken = requested.GetPublicKeyToken();
        if (requestedToken is { Length: > 0 } && !requestedToken.SequenceEqual(candidate.Name.GetPublicKeyToken() ?? []))
        {
            return null;
        }

        return Assembly.LoadFrom(candidate.Path);
    }

    private static bool IsModuleAssembly(Assembly assembly) =>
        !assembly.IsDynamic &&
        assembly.Location.StartsWith(s_moduleDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, (string Path, AssemblyName Name)> FindDependencies()
    {
        var assemblies = new Dictionary<string, (string Path, AssemblyName Name)>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(s_dependencyDirectory))
        {
            return assemblies;
        }

        foreach (string path in Directory.EnumerateFiles(s_dependencyDirectory, "*.dll"))
        {
            try
            {
                AssemblyName name = AssemblyName.GetAssemblyName(path);
                if (name.Name is not null)
                {
                    assemblies[name.Name] = (path, name);
                }
            }
            catch (BadImageFormatException)
            {
                // Not a managed assembly.
            }
        }

        return assemblies;
    }
#endif
}
