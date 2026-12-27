#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI.Widgets
{
    public partial class GameView
    {
        public override IReadOnlyList<InputBinding> GetBindings()
        {
            var bindings = new List<InputBinding>(base.GetBindings());
            bindings.AddRange(Host.GetGameBindings());
            return bindings;
        }
    }
}
