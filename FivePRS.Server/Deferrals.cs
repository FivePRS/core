using System.Collections.Generic;
using CitizenFX.FiveM.Shared.FuncRef;

namespace FivePRS.Server
{
    internal sealed class Deferrals
    {
        private readonly IDictionary<string, FunctionReference>? _functions;

        public Deferrals(IDictionary<string, FunctionReference>? functions) => _functions = functions;

        public void Defer() => Call("defer");

        public void Update(string message) => Call("update", message);

        public void Handover(object data) => Call("handover", data);

        public void Done(string? reason = null)
        {
            if (reason is null) Call("done");
            else Call("done", reason);
        }

        private void Call(string name, params object[] args)
        {
            if (_functions is not null && _functions.TryGetValue(name, out var function))
                function.CallVoid(args);
        }
    }
}
