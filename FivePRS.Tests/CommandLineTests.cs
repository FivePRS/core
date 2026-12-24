using System.Linq;
using FivePRS.Core.Text;
using Xunit;

namespace FivePRS.Tests
{
    public class CommandLineTests
    {
        [Theory]
        [InlineData("fiveprs", new string[0])]
        [InlineData("", new string[0])]
        [InlineData("backup 2 npc", new[] { "2", "npc" })]
        [InlineData("  er_status   available  ", new[] { "available" })]
        [InlineData("fprs_coords \"mission row\" armory", new[] { "mission row", "armory" })]
        [InlineData("fprs_note \"\"", new[] { "" })]
        public void Arguments_SkipsCommandNameAndKeepsQuotedArguments(string raw, string[] expected)
        {
            Assert.Equal(expected, CommandLine.Arguments(raw).Cast<string>().ToArray());
        }
    }
}
