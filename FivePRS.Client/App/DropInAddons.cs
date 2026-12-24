using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CitizenFX.Base;
using FivePRS.Client.Callouts;
using FivePRS.Client.Terminal;
using FivePRS.Core.Models;

namespace FivePRS.Client.App
{
    internal static class DropInAddons
    {
        private const string ScriptSuffix = ".net";

        private static readonly string[] BuiltIn =
        {
            "FivePRS.Client.net", "FivePRS.Police.net", "FivePRS.Fire.net", "FivePRS.EMS.net",
        };

        public static List<AdminAddon> Loaded()
        {
            var addons = new List<AdminAddon>();
            foreach (var assembly in AssemblyHelper.GetScriptAssemblies())
            {
                var name = assembly.GetName().Name ?? string.Empty;
                if (!name.EndsWith(ScriptSuffix, StringComparison.Ordinal) || BuiltIn.Contains(name)) continue;

                addons.Add(new AdminAddon
                {
                    Name = name.Substring(0, name.Length - ScriptSuffix.Length),
                    Kind = KindOf(assembly),
                });
            }
            return addons;
        }

        private static string KindOf(Assembly assembly)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(type => type is not null).ToArray()!;
            }

            if (types.Any(type => !type.IsAbstract && type.IsSubclassOf(typeof(CalloutBase)))) return "Callout";
            if (types.Any(type => !type.IsAbstract && type.IsSubclassOf(typeof(TerminalApp)))) return "App";
            return "Plugin";
        }
    }
}
