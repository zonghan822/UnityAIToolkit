using UnityEngine;

namespace AIToolkit {

    //On a string field holding a Custom utility input name (UtilityInputs.Register): a dropdown of the registered
    //names next to the text field in the Inspector / Behavior Editor.
    //`onlyWhenCustom`: only offer it while the sibling `input` field is set to Custom (a Utility Consideration's Key
    //is a blackboard key for its other inputs).
    public class UtilityInputNameAttribute : PropertyAttribute {
        public bool onlyWhenCustom;
    }
}
