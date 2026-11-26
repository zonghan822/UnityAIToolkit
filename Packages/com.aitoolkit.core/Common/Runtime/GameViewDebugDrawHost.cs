using UnityEngine;

namespace AIToolkit.Common {

    //Created by GameViewDebugDraw while playing (hidden): draws its shapes late in the frame, and its labels
    [AddComponentMenu("")]
    [DefaultExecutionOrder(10000)]
    internal class GameViewDebugDrawHost : MonoBehaviour {
        private void LateUpdate() => GameViewDebugDraw.DrawShapes();

        private void OnGUI() {
            GUI.depth = -50;
            GameViewDebugDraw.DrawLabels();
        }
    }
}
