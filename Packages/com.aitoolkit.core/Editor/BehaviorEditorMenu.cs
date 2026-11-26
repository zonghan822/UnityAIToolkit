using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIToolkit.Editor {

    //A ready-made node for the Behavior Editor's Add menu: a node type plus settings, e.g. a Press Action
    //node already set to the game's Jump action
    public struct BTNodePreset {
        public string menuPath;         //under Add / Add Child, e.g. "Input Actions/Jump"
        public Type type;
        public Action<BTNode> setup;    //fills in the new node's fields

        public BTNodePreset(string menuPath, Type type, Action<BTNode> setup) {
            this.menuPath = menuPath;
            this.type = type;
            this.setup = setup;
        }
    }

    //Lets other editor code add entries to the Behavior Editor's Add menu, worked out each time the menu
    //opens (so they follow the project, e.g. new input actions). Register from an [InitializeOnLoad] class.
    public static class BehaviorEditorMenu {
        private static readonly List<Func<IEnumerable<BTNodePreset>>> s_providers = new List<Func<IEnumerable<BTNodePreset>>>();

        public static void AddProvider(Func<IEnumerable<BTNodePreset>> provider) {
            if (provider != null && !s_providers.Contains(provider)) s_providers.Add(provider);
        }

        public static void RemoveProvider(Func<IEnumerable<BTNodePreset>> provider) => s_providers.Remove(provider);

        internal static List<BTNodePreset> Presets() {
            var all = new List<BTNodePreset>();
            foreach (Func<IEnumerable<BTNodePreset>> provider in s_providers) {
                try {
                    IEnumerable<BTNodePreset> presets = provider();
                    if (presets == null) continue;
                    foreach (BTNodePreset p in presets) {
                        if (p.type != null && typeof(BTNode).IsAssignableFrom(p.type) && !p.type.IsAbstract) all.Add(p);
                    }
                }
                catch (Exception e) {
                    Debug.LogException(e);
                }
            }
            return all;
        }
    }
}
