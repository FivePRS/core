using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace FivePRS.Tests
{
    public class ClientAssemblyCompatibilityTests
    {
        private static readonly string[] RuntimeProvidedPrefixes =
        {
            "CitizenFX.Base.",
            "MessagePack",
            "Microsoft.NET.StringTools",
        };

        public static IEnumerable<object[]> AllShippedClientAssemblies() =>
            Directory.GetFiles(ClientDirectory(), "*.dll")
                .Where(path => !IsRuntimeProvided(Path.GetFileName(path)))
                .Select(path => new object[] { Path.GetFileName(path) });

        [Theory]
        [MemberData(nameof(AllShippedClientAssemblies))]
        public void ClientAssembly_HasNoPInvoke(string fileName)
        {
            using var stream = File.OpenRead(Path.Combine(ClientDirectory(), fileName));
            using var pe     = new PEReader(stream);
            var reader       = pe.GetMetadataReader();

            var pinvokes = reader.MethodDefinitions
                .Select(reader.GetMethodDefinition)
                .Where(method => (method.Attributes & MethodAttributes.PinvokeImpl) != 0)
                .Select(method => reader.GetString(method.Name))
                .ToList();

            Assert.True(pinvokes.Count == 0,
                $"{fileName} declares P/Invoke methods ({string.Join(", ", pinvokes)}), which FiveM's C# sandbox refuses to load.");
        }

        [Fact]
        public void ClientBuild_DoesNotShipRuntimeAssemblies()
        {
            var shipped = Directory.GetFiles(ClientDirectory(), "*.dll")
                .Select(Path.GetFileName)
                .Where(name => IsRuntimeProvided(name!))
                .ToList();

            Assert.True(shipped.Count == 0,
                $"bin/client contains {string.Join(", ", shipped)}. FiveM provides these assemblies; shipping a copy can load a mismatched version.");
        }

        [Theory]
        [InlineData("client", "CitizenFX.FiveM.Client.dll")]
        [InlineData("client", "CitizenFX.FiveM.Shared.dll")]
        [InlineData("server", "CitizenFX.FiveM.Server.dll")]
        [InlineData("server", "CitizenFX.FiveM.Shared.dll")]
        public void Build_ShipsFiveMEntrypointAssemblies(string side, string fileName)
        {
            Assert.True(File.Exists(Path.Combine(RepoRoot(), "bin", side, fileName)),
                $"bin/{side} is missing {fileName}. FiveM loads the script entrypoint from it, so the resource fails with \"Cannot find Entrypoint class\".");
        }

        public static IEnumerable<object[]> ShippedFivePrsAssemblies() =>
            new[] { "client", "server" }
                .SelectMany(side => Directory.GetFiles(Path.Combine(RepoRoot(), "bin", side), "FivePRS.*.dll")
                    .Select(path => new object[] { side, Path.GetFileName(path) }));

        [Theory]
        [MemberData(nameof(ShippedFivePrsAssemblies))]
        public void Assembly_HasNoModuleLevelMethods(string side, string fileName)
        {
            using var stream = File.OpenRead(Path.Combine(RepoRoot(), "bin", side, fileName));
            using var pe     = new PEReader(stream);
            var reader       = pe.GetMetadataReader();

            var module  = reader.GetTypeDefinition(reader.TypeDefinitions.First());
            var methods = module.GetMethods().Select(handle => reader.GetString(reader.GetMethodDefinition(handle).Name)).ToList();

            Assert.True(methods.Count == 0,
                $"{side}/{fileName} defines {string.Join(", ", methods)} on <Module>. FiveM's IL verifier fails on module-level methods " +
                "(for example a [ModuleInitializer]), and every script in the assembly then fails to start.");
        }

        private static bool IsRuntimeProvided(string fileName) =>
            RuntimeProvidedPrefixes.Any(prefix => fileName.StartsWith(prefix, StringComparison.Ordinal));

        private static string ClientDirectory()
        {
            var dir = Path.Combine(RepoRoot(), "bin", "client");
            if (!Directory.Exists(dir))
                throw new InvalidOperationException($"{dir} not found; build FivePRS.sln before running tests.");
            return dir;
        }

        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FivePRS.sln")))
                dir = dir.Parent;
            return dir!.FullName;
        }
    }
}
