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

using System.Threading;

/// <summary>
///   Makes HtmlPdf.Engine and its dependencies, which live in the module's Dependencies folder, loadable
///   without exposing them to the rest of the PowerShell session. See <see cref="DependencyResolver"/>.
/// </summary>
public sealed class ModuleInitializer : IModuleAssemblyInitializer, IModuleAssemblyCleanup
{
    // The module can be imported into several runspaces of the same process.
    private static int s_importCount;

    void IModuleAssemblyInitializer.OnImport()
    {
        if (Interlocked.Increment(ref s_importCount) == 1)
        {
            DependencyResolver.Register();
        }
    }

    void IModuleAssemblyCleanup.OnRemove(PSModuleInfo psModuleInfo)
    {
        if (Interlocked.Decrement(ref s_importCount) == 0)
        {
            DependencyResolver.Unregister();
        }
    }
}
