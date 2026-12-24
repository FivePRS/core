using System.Collections.Generic;
using System.Text;

namespace FivePRS.Core.Text
{
    public static class CommandLine
    {
        public static List<object> Arguments(string rawCommand)
        {
            var tokens = new List<object>();
            var current = new StringBuilder();
            var quoted = false;
            var inToken = false;

            foreach (var c in rawCommand)
            {
                if (c == '"')
                {
                    quoted = !quoted;
                    inToken = true;
                }
                else if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (inToken) tokens.Add(current.ToString());
                    current.Clear();
                    inToken = false;
                }
                else
                {
                    current.Append(c);
                    inToken = true;
                }
            }

            if (inToken) tokens.Add(current.ToString());
            if (tokens.Count > 0) tokens.RemoveAt(0);
            return tokens;
        }
    }
}
