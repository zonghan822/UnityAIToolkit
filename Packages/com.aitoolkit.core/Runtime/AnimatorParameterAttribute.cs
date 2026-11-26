using UnityEngine;

namespace AIToolkit {

    //On a string field: pick one of the parameters of the object's Animator Controller from a dropdown in the
    //Inspector, filtered to one type. `animatorField`: the field holding the Animator (empty: the Animator on the
    //object or its children).
    public class AnimatorParameterAttribute : PropertyAttribute {
        //The parameter types it lists (usually one)
        public readonly AnimatorControllerParameterType[] types;
        public readonly string animatorField;

        public AnimatorParameterAttribute(AnimatorControllerParameterType type, string animatorField = "animator") {
            types = new[] { type };
            this.animatorField = animatorField;
        }

        //Either of two types, e.g. a jump that's a Trigger in one Animator and a Bool in another
        public AnimatorParameterAttribute(AnimatorControllerParameterType type, AnimatorControllerParameterType orType, string animatorField = "animator") {
            types = new[] { type, orType };
            this.animatorField = animatorField;
        }
    }
}
