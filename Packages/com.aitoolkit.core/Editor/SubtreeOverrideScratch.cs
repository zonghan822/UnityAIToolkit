using UnityEngine;

namespace AIToolkit.Editor {

    //Holds a copy of one subtree node so its values can be drawn and edited with the normal Inspector fields
    //in a Run Subtree node's Overrides section. Never saved.
    internal class SubtreeOverrideScratch : ScriptableObject {
        [SerializeReference] public BTNode node;
    }
}
