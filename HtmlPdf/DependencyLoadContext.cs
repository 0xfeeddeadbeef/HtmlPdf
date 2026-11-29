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

#if NET

namespace HtmlPdf;

using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

/// <summary>
///   Private load context for HtmlPdf.Engine and the dependencies listed in its deps.json.
/// </summary>
internal sealed class DependencyLoadContext(string engineAssemblyPath) : AssemblyLoadContext("HtmlPdf", isCollectible: false)
{
    private readonly AssemblyDependencyResolver _resolver = new(engineAssemblyPath);

    // Assemblies that are not the engine's own dependencies (e.g. the framework) come from the default context.
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        string? path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is not null && File.Exists(path) ? LoadFromAssemblyPath(path) : null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is not null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
    }
}

#endif
