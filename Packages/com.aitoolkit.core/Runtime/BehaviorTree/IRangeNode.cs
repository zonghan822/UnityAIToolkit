namespace AIToolkit {

    //A node that checks a distance around the agent, e.g. Is Target In Range.
    //The AI Debugger draws each one as a ring around the agent (and the agent's gizmo does at edit time),
    //so custom nodes that check a distance can show up too by implementing this.
    public interface IRangeNode {
        float Range { get; }
    }
}
