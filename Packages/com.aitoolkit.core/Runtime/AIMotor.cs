using UnityEngine;

namespace AIToolkit {

    //Optional movement driver for an AIAgent. Put one on the same object and the agent moves through it
    //instead of its NavMeshAgent or its built-in straight-line walk. E.g. the Simulator's SimulatedPlayer
    //moves a player character by pressing its input, so the same trees run real player characters.
    public abstract class AIMotor : MonoBehaviour {
        //Called every frame the brain runs. Read agent.HasDestination / Destination / IsRunning and move towards it.
        public abstract void Drive(AIAgent agent);

        //Turn towards a point (called every frame by nodes such as Face Target, Attack Target, Look Around)
        public abstract void Face(AIAgent agent, Vector3 point);

        //The agent stopped moving (Stop Moving, or its brain was paused)
        public virtual void Stop(AIAgent agent) { }

        //Metres per second, for the AI Debugger and animation
        public abstract float CurrentSpeed { get; }

        //The route being followed, for the AI Debugger. Returns how many corners were written.
        public virtual int GetPathCorners(Vector3[] corners) => 0;

        //False if something else (e.g. the character's own controller) already animates the character
        public virtual bool DrivesAnimator => false;
    }
}
