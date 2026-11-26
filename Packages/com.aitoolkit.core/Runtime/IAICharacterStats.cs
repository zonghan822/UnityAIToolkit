namespace AIToolkit {

    //Put on a component next to an AI Agent to give it the character's own movement stats (e.g. from a class or
    //stats system), so the agent moves and jumps like that character would as a player.
    //While HasStats is false, the agent uses its own Walk Speed, Run Speed and Jump Height.
    public interface IAICharacterStats {
        bool HasStats { get; }
        float WalkSpeed { get; }
        float RunSpeed { get; }
        float JumpHeight { get; }
    }
}
