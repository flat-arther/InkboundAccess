#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    public static class KeyboardHost
    {
        public static Action Silence = () => {};
        public static Func<Key,string?> KeyName = _ => null;
        public static Func<IEnumerable<InputBinding>> GetGameBindings = () => Array.Empty<InputBinding>();
        public static Func<Action<KeyboardInput>,IDisposable?> SubscribeInput = _ => null;
        public static Func<Action,IDisposable?> SubscribeReset = _ => null;
    }
}
