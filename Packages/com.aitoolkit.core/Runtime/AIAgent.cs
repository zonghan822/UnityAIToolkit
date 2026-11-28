using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace AIToolkit {

    //Runs a BehaviorTreeAsset, owns the blackboard, perception and movement,
    //and records its history for the AI Debugger.
    [DisallowMultipleComponent]
    [AddComponentMenu("AI Toolkit/AI Agent")]
    public class AIAgent : MonoBehaviour {
        // --------VARIABLES AND DECLARATIONS---------

        public static readonly List<AIAgent> All = new List<AIAgent>();

        //Statics survive entering Play Mode when domain reload is off, so start each session clean
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            All.Clear();
        }

        [Header("Brain")]
        public BehaviorTreeAsset behaviorTree;
        [Tooltip("Tree ticks per second. 0 = every frame.")]
        public float tickRate = 0f;

        [Header("Movement")]
        [Tooltip("Replaced by the character's own move speed when a component on it provides stats (IAICharacterStats, e.g. from a stats or class system).")]
        public float walkSpeed = 2f;
        [Tooltip("Replaced by the character's own run speed when a component on it provides stats (IAICharacterStats, e.g. from a stats or class system).")]
        public float runSpeed = 4.5f;
        [Tooltip("Degrees per second")]
        public float turnSpeed = 540f;
        public float stoppingDistance = 0.35f;

        [Header("Jumping (NavMesh Links)")]
        [Tooltip("Cross NavMesh Links (gaps, ledges, low walls) with a jump arc instead of the NavMeshAgent's straight slide. Needs a NavMeshAgent.")]
        public bool jumpAcrossLinks = true;
        [Tooltip("How high it jumps (metres above where it takes off), like the player's Jump Height. " +
                 "Replaced by the character's own jump height when a component on it provides one (IAICharacterStats, e.g. from a stats or class system).")]
        [Min(0f)] public float jumpHeight = 1.2f;
        [Tooltip("Pulls it back down, like the player's Gravity (theirs is -15). Sets how long a jump lasts.")]
        public float jumpGravity = -15f;

        [Header("Perception")]
        [Tooltip("Goes after the nearest visible object on these layers. Leave as Nothing to use Target / Target Tag instead.")]
        public LayerMask targetLayers = 0;
        [Tooltip("Fixed target. Leave empty to find by tag on Start. Not used when Target Layers is set.")]
        public Transform target;
        public string targetTag = "Player";
        public float viewDistance = 12f;
        [Range(10f, 360f)] public float viewAngle = 100f;
        [Tooltip("How far up/down it can see, in degrees. 180 = no limit. Only used with Target Layers.")]
        [Range(10f, 180f)] public float verticalViewAngle = 180f;
        public float eyeHeight = 1.5f;
        [Tooltip("Target is always sensed inside this radius, even from behind")]
        public float proximityRadius = 1.5f;
        public LayerMask obstacleMask = ~0;

        [Header("Patrol")]
        public Transform[] waypoints;

        [Header("Animation")]
        [Tooltip("Optional. Empty: uses the Animator on this object or its children, if any.")]
        public Animator animator;
        [Tooltip("Float set to the movement speed (m/s). None: skipped.")]
        [AnimatorParameter(AnimatorControllerParameterType.Float)]
        public string speedParameter = "Speed";
        [Tooltip("Bool set to whether the CharacterController is on the ground. None: skipped.")]
        [AnimatorParameter(AnimatorControllerParameterType.Bool)]
        public string groundedParameter = "Grounded";
        [Tooltip("Float kept at 1. Some controllers scale playback by it (e.g. Starter Assets' MotionSpeed). None: skipped.")]
        [AnimatorParameter(AnimatorControllerParameterType.Float)]
        public string motionSpeedParameter = "MotionSpeed";
        [Tooltip("Jumping across a NavMesh Link. A Bool is true from take-off until it lands; a Trigger fires at take-off. " +
                 "Grounded is also false while in the air. None: skipped.")]
        [AnimatorParameter(AnimatorControllerParameterType.Bool, AnimatorControllerParameterType.Trigger)]
        [UnityEngine.Serialization.FormerlySerializedAs("jumpTrigger")]
        public string jumpParameter = "Jump";
        [Tooltip("Bool set once it has been in the air a moment (0.15 s, like the player's Fall Timeout) until it lands. None: skipped.")]
        [AnimatorParameter(AnimatorControllerParameterType.Bool)]
        public string freeFallParameter = "FreeFall";
        [Tooltip("How quickly the animation speed follows the movement speed")]
        public float speedSmoothing = 10f;

        [Header("Debug")]
        public bool recordHistory = true;
        [Tooltip("Seconds between recorded frames")]
        public float recordInterval = 0.1f;
        [Tooltip("How many seconds of history the AI Debugger can scrub back through")]
        public float historySeconds = 60f;

        public Blackboard Blackboard { get; private set; }
        public BehaviorTreeRunner Runner { get; private set; }
        public AIDebugTrace Trace { get; private set; }

        public Transform Target => target;
        //The collider that was seen (Target Layers only), e.g. for aiming at the body rather than the feet
        public Collider TargetCollider { get; private set; }
        public bool TargetVisible { get; private set; }
        public float DistanceToTarget { get; private set; } = float.PositiveInfinity;

        public bool HasDestination { get; private set; }
        public Vector3 Destination { get; private set; }
        public bool IsRunning { get; private set; }
        public float CurrentSpeed { get; private set; }

        //In the air, jumping across a NavMesh Link
        public bool IsJumping { get; private set; }
        //For game scripts, e.g. a jump or landing sound
        public event System.Action<AIAgent> JumpStarted;
        public event System.Action<AIAgent> Landed;

        //Paused: still perceives and records, but the tree doesn't run and the agent doesn't move
        //(e.g. while a person takes over a simulated player)
        public bool BrainPaused { get; private set; }

        public int WaypointIndex { get; private set; }
        public Transform CurrentWaypoint => waypoints != null && waypoints.Length > 0 ? waypoints[WaypointIndex % waypoints.Length] : null;

        private CharacterController m_controller;
        private NavMeshAgent m_nav;
        private Vector3 m_facePoint;
        private float m_faceUntil;
        private bool m_navRotates = true;   //the NavMeshAgent's own Update Rotation setting, restored after FaceWhileMoving
        private AIMotor m_motor;
        private bool m_warnedOffNavMesh;
        private readonly Collider[] m_hits = new Collider[64];

        //Animator parameters that exist on the controller (0 = missing, skipped)
        private int m_speedHash, m_groundedHash, m_motionSpeedHash, m_jumpHash, m_freeFallHash;
        private bool m_jumpIsBool;
        //Seconds in the air before FreeFall turns on (the player's Fall Timeout)
        private const float FallTimeout = 0.15f;
        private IAICharacterStats m_stats;

        //The jump in progress: from, to, when it started and how long it takes
        private Vector3 m_jumpFrom, m_jumpTo;
        private float m_jumpStart, m_jumpTime, m_jumpUpSpeed, m_jumpPull;
        private bool m_stopAfterJump, m_jumpOverLink, m_freeFalling;
        private float m_animSpeed;
        private float m_nextTickTime;
        private float m_nextRecordTime;
        private BTNode m_lastBranch;


        // --------UNITY-------

        private void Awake() {
            Blackboard = new Blackboard();
            Trace = new AIDebugTrace();
            Blackboard.Changed += OnBlackboardChanged;

            m_controller = GetComponent<CharacterController>();
            m_nav = GetComponent<NavMeshAgent>();
            if (m_nav != null) m_navRotates = m_nav.updateRotation;
            m_motor = GetComponent<AIMotor>();
            m_stats = GetComponent<IAICharacterStats>();
            SetupAnimator();
        }

        private void OnEnable() {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable() {
            All.Remove(this);
            //Switched off mid-jump: land at the far end rather than hang in the air
            if (IsJumping) {
                transform.position = m_jumpTo;
                FinishJump();
            }
            //Asleep or switched off: stand still on the ground rather than freeze mid-run or in a fall pose
            m_animSpeed = 0f;
            if (DrivesAnimator) ApplyAnimator(true);
        }

        private void Start() {
            //A motor added after this agent (e.g. by the Simulator at Play) is picked up here
            if (m_motor == null) m_motor = GetComponent<AIMotor>();

            if (target == null && targetLayers.value == 0 && !string.IsNullOrEmpty(targetTag)) {
                GameObject found = null;
                try { found = GameObject.FindWithTag(targetTag); }
                catch (UnityException) { Debug.LogWarning($"AIAgent: tag \"{targetTag}\" is not defined", this); }
                if (found != null) target = found.transform;
            }

            Trace.maxFrames = Mathf.Max(10, Mathf.CeilToInt(historySeconds / Mathf.Max(0.01f, recordInterval)));

            if (Runner != null) {
                //already given a tree with SetBehaviorTree
            }
            else if (behaviorTree != null) {
                Runner = new BehaviorTreeRunner(behaviorTree, this, Blackboard) { Trace = Trace };
            }
            else {
                Debug.LogWarning($"AIAgent \"{name}\" has no Behavior Tree assigned", this);
            }
        }

        private void OnDestroy() {
            Runner?.Dispose();
        }

        private void Update() {
            UpdatePerception();

            if (!BrainPaused && Runner != null && Time.time >= m_nextTickTime) {
                m_nextTickTime = tickRate > 0f ? Time.time + 1f / tickRate : 0f;
                Runner.Tick();

                if (Runner.ActiveBranch != m_lastBranch) {
                    string from = m_lastBranch != null ? m_lastBranch.DisplayName : "None";
                    string to = Runner.ActiveBranch != null ? Runner.ActiveBranch.DisplayName : "None";
                    Trace.AddEvent(AIEventType.Branch, $"Behaviour: {from} → {to}", Runner.ActiveBranch != null ? Runner.ActiveBranch.index : -1);
                    m_lastBranch = Runner.ActiveBranch;
                }
            }

            //A jump in the air always lands, even if the brain was paused mid-jump
            if (!BrainPaused || IsJumping) UpdateMovement();
            UpdateAnimator();

            if (recordHistory && Time.time >= m_nextRecordTime) {
                m_nextRecordTime = Time.time + recordInterval;
                Trace.Record(this);
            }
        }


        // --------PERCEPTION-------

        //Being hit: the direction the last hit came from (from the agent toward its source, flat), and when.
        //Only the direction is known, not where the attacker is. Behavior tree nodes decide what to do about it
        //(Was Hit Recently, Face Hit Direction, the Seconds Since Hit utility input).
        public Vector3 LastHitDirection { get; private set; }
        public float LastHitTime { get; private set; } = float.NegativeInfinity;
        public float SecondsSinceHit => Time.time - LastHitTime;

        //Game code calls this when the agent takes damage, with the direction the hit came from (e.g. minus a bullet's
        //travel direction). It only records the hit (and writes the direction to the blackboard as Hit Direction);
        //the toolkit doesn't know how damage works, and the tree decides how to react.
        public void NoticeHitFrom(Vector3 direction) {
            direction.y = 0f;
            if (!isActiveAndEnabled || direction.sqrMagnitude < 0.0001f) return;
            LastHitDirection = direction.normalized;
            LastHitTime = Time.time;
            Blackboard?.Set(BBKeys.HitDirection, LastHitDirection);
            Trace?.AddEvent(AIEventType.Custom, TargetVisible ? "Hit" : "Hit from out of sight");
        }

        //Forgets the last hit, e.g. once a node has reacted to it
        public void ForgetHit() {
            LastHitTime = float.NegativeInfinity;
            Blackboard?.Remove(BBKeys.HitDirection);
        }

        private void UpdatePerception() {
            bool visible = false;

            //Target Layers: the nearest visible one this frame; the last one seen stays as `target` for searching
            if (targetLayers.value != 0) {
                visible = FindNearestOnLayers(out Transform seen, out Collider seenCollider);
                if (visible) {
                    target = seen;
                    TargetCollider = seenCollider;
                }
                DistanceToTarget = target != null ? Vector3.Distance(transform.position, target.position) : float.PositiveInfinity;
            }
            else if (target != null) {
                Vector3 toTarget = target.position - transform.position;
                DistanceToTarget = toTarget.magnitude;
                visible = DistanceToTarget <= proximityRadius || HasLineOfSight(toTarget);
            }
            else {
                DistanceToTarget = float.PositiveInfinity;
            }

            TargetVisible = visible;
            Blackboard.Set(BBKeys.TargetVisible, visible);
            if (visible) {
                Blackboard.Set(BBKeys.Target, target);
                Blackboard.Set(BBKeys.LastKnownPosition, target.position);
            }
        }

        //Nearest object on targetLayers inside the vision cone (or close range), not behind a wall
        private bool FindNearestOnLayers(out Transform found, out Collider foundCollider) {
            found = null;
            foundCollider = null;

            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            int count = Physics.OverlapSphereNonAlloc(eye, viewDistance, m_hits, targetLayers, QueryTriggerInteraction.Collide);
            float best = float.PositiveInfinity;

            for (int i = 0; i < count; i++) {
                Collider c = m_hits[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;

                Vector3 aim = c.bounds.center;
                Vector3 delta = aim - eye;
                float distance = delta.magnitude;
                if (distance > viewDistance || distance >= best) continue;

                if (distance > proximityRadius) {
                    Vector3 flat = new Vector3(delta.x, 0f, delta.z);
                    if (viewAngle < 360f && Vector3.Angle(transform.forward, flat) > viewAngle * 0.5f) continue;
                    if (verticalViewAngle < 180f && Mathf.Abs(Mathf.Atan2(delta.y, flat.magnitude) * Mathf.Rad2Deg) > verticalViewAngle * 0.5f) continue;
                }

                Transform root = LayerRoot(c.transform);
                if (!HasClearLine(eye, aim, root)) continue;

                best = distance;
                found = root;
                foundCollider = c;
            }
            return found != null;
        }

        //Topmost parent still on a target layer, so a character's child colliders count as the character
        private Transform LayerRoot(Transform t) {
            while (t.parent != null && (targetLayers.value & (1 << t.parent.gameObject.layer)) != 0) t = t.parent;
            return t;
        }

        //True if nothing on obstacleMask lies between the two points, ignoring this agent and `ignore` (the target)
        private bool HasClearLine(Vector3 from, Vector3 to, Transform ignore) {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.0001f) return true;

            foreach (RaycastHit hit in Physics.RaycastAll(from, delta / length, length, obstacleMask, QueryTriggerInteraction.Ignore)) {
                if (hit.transform.IsChildOf(transform)) continue;
                if (ignore != null && hit.transform.IsChildOf(ignore)) continue;
                return false;
            }
            return true;
        }

        //Nothing on the Obstacle Mask between this agent's eyes and its target's, whichever way either is facing:
        //the target could see (or shoot) this agent. Unlike TargetVisible, ignores the vision cone and view distance.
        public bool HasClearLineToTarget =>
            target != null && HasClearLine(transform.position + Vector3.up * eyeHeight, target.position + Vector3.up * eyeHeight, target);

        //Where to aim at the target: the centre of the collider that was seen, else chest height
        public Vector3 TargetAimPoint => TargetCollider != null ? TargetCollider.bounds.center
            : target != null ? target.position + Vector3.up * eyeHeight : transform.position;

        private bool HasLineOfSight(Vector3 toTarget) {
            if (DistanceToTarget > viewDistance) return false;

            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            if (Vector3.Angle(transform.forward, flat) > viewAngle * 0.5f) return false;

            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 aim = target.position + Vector3.up * eyeHeight;
            if (Physics.Linecast(eye, aim, out RaycastHit hit, obstacleMask, QueryTriggerInteraction.Ignore)) {
                return hit.transform == target || hit.transform.IsChildOf(target);
            }
            return true;
        }


        // --------MOVEMENT (called by action nodes)-------

        public bool HasArrived {
            get {
                if (!HasDestination) return true;
                if (UsingNavMesh) return !m_nav.pathPending && m_nav.remainingDistance <= stoppingDistance;
                Vector3 d = Destination - transform.position;
                d.y = 0f;
                return d.magnitude <= stoppingDistance;
            }
        }

        private bool UsingNavMesh => m_nav != null && m_nav.enabled && m_nav.isOnNavMesh;

        //True while moving along a NavMesh path (false when walking in a straight line)
        public bool HasNavMeshPath => UsingNavMesh && m_nav.hasPath;

        //Fills `corners` with the NavMesh route being followed (agent position first, destination last)
        //and returns how many were written. 0 when not following a NavMesh path.
        public int GetPathCorners(Vector3[] corners) {
            if (corners == null) return 0;
            if (m_motor != null) return m_motor.GetPathCorners(corners);
            if (!HasNavMeshPath) return 0;
            return m_nav.path.GetCornersNonAlloc(corners);
        }

        public void MoveTo(Vector3 destination, bool run) {
            HasDestination = true;
            Destination = destination;
            IsRunning = run;
            m_stopAfterJump = false;
            WarnIfOffNavMesh();

            if (UsingNavMesh) {
                m_nav.speed = run ? RunSpeedNow : WalkSpeedNow;
                m_nav.stoppingDistance = stoppingDistance;
                m_nav.SetDestination(destination);
            }
        }

        //Has a NavMeshAgent but isn't standing on a NavMesh: say so once, instead of quietly walking in straight lines
        private void WarnIfOffNavMesh() {
            if (m_warnedOffNavMesh || m_nav == null || !m_nav.enabled || m_nav.isOnNavMesh) return;
            m_warnedOffNavMesh = true;
            Debug.LogWarning($"AIAgent \"{name}\" has a NavMeshAgent but is not on a NavMesh, so it walks in straight lines " +
                             "(no pathfinding). Bake a NavMesh under it, or move it onto the baked area.", this);
        }

        public void StopMoving() {
            HasDestination = false;
            IsRunning = false;
            if (m_motor != null) m_motor.Stop(this);
            //A jump is always finished: stop once it lands
            else if (IsJumping) m_stopAfterJump = true;
            else if (UsingNavMesh) m_nav.ResetPath();
        }

        //Keeps facing `point` while moving, instead of turning to face the way it walks: e.g. backing away from the
        //target while watching it (Keep Distance). Call it every tick it should apply; it lapses by itself when not
        //called for a moment, so a node that forgets to let go doesn't leave the agent stuck facing one way.
        public void FaceWhileMoving(Vector3 point) {
            m_facePoint = point;
            m_faceUntil = Time.time + 0.2f;
        }

        //Back to facing the way it walks straight away
        public void StopFacingWhileMoving() {
            m_faceUntil = 0f;
        }

        //Facing a point while moving (FaceWhileMoving)
        public bool IsFacingWhileMoving => Time.time < m_faceUntil;

        //NavMeshAgent turns the agent to its velocity unless told not to; switched off only while FaceWhileMoving applies
        private void UpdateFacingWhileMoving() {
            bool facing = IsFacingWhileMoving;
            bool rotate = !facing && m_navRotates;
            if (m_nav != null && m_nav.enabled && m_nav.updateRotation != rotate) m_nav.updateRotation = rotate;
            if (facing) FaceTowards(m_facePoint);
        }

        public void FaceTowards(Vector3 point) {
            if (m_motor != null) {
                m_motor.Face(this, point);
                return;
            }
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
        }

        public void AdvanceWaypoint() {
            if (waypoints != null && waypoints.Length > 0) WaypointIndex = (WaypointIndex + 1) % waypoints.Length;
        }

        private void UpdateMovement() {
            //A Jump node's jump: the NavMeshAgent is off until it lands, so this comes first
            if (IsJumping && !m_jumpOverLink) {
                UpdateJumpArc();
                return;
            }
            if (m_motor != null) {
                m_motor.Drive(this);
                CurrentSpeed = m_motor.CurrentSpeed;
                return;
            }
            if (UsingNavMesh) {
                if (UpdateLinkJump()) return;
                CurrentSpeed = m_nav.velocity.magnitude;
                UpdateFacingWhileMoving();
                return;
            }

            Vector3 velocity = Vector3.zero;
            if (HasDestination && !HasArrived) {
                Vector3 dir = Destination - transform.position;
                dir.y = 0f;
                dir.Normalize();
                if (IsFacingWhileMoving) FaceTowards(m_facePoint);
                else FaceTowards(transform.position + dir);
                velocity = dir * (IsRunning ? RunSpeedNow : WalkSpeedNow);
            }

            CurrentSpeed = velocity.magnitude;
            if (m_controller != null && m_controller.enabled) m_controller.SimpleMove(velocity);
            else transform.position += velocity * Time.deltaTime;
        }


        //NavMesh Links: the NavMeshAgent stops at the link (auto-traverse off) and this moves the agent along an arc
        //to the far end. True while it's in the air.
        private bool UpdateLinkJump() {
            bool wantsJumps = jumpAcrossLinks;
            if (m_nav.autoTraverseOffMeshLink == wantsJumps) m_nav.autoTraverseOffMeshLink = !wantsJumps;
            if (!IsJumping && (!wantsJumps || !m_nav.isOnOffMeshLink)) return false;

            if (!IsJumping) StartJump(m_nav.currentOffMeshLinkData.endPos + Vector3.up * m_nav.baseOffset, -1f, true);
            UpdateJumpArc();
            return true;
        }

        //Jumps to `landing` on the same arc as a link jump, with the same animation: e.g. a Jump node's hop, dodge or pounce.
        //`height`: metres above the take-off, below 0 for the usual jump height. With a NavMeshAgent it lands on the NavMesh (the nearest point
        //within 2 m of `landing`), or doesn't jump. False if it can't jump: already in the air, no NavMesh there, or moved
        //by a motor (e.g. a Simulator player, which jumps with its own controls).
        public bool JumpTo(Vector3 landing, float height = -1f) {
            if (IsJumping || m_motor != null) return false;

            if (m_nav != null && m_nav.enabled) {
                if (!NavMesh.SamplePosition(landing, out NavMeshHit hit, 2f, m_nav.areaMask)) return false;
                landing = hit.position + Vector3.up * m_nav.baseOffset;
                if (m_nav.isOnNavMesh) m_nav.ResetPath();
                //Off while in the air, or it would pull the agent back onto the NavMesh
                m_nav.enabled = false;
            }
            if (m_controller != null) m_controller.enabled = false;

            StartJump(landing, height, false);
            return true;
        }

        //True while something on it (e.g. the class system's Character) provides the character's own movement stats
        public bool UsesCharacterStats => m_stats != null && m_stats.HasStats;

        //Speeds and jump height: the character's own when something on it provides them, else the fields above
        public float WalkSpeedNow => UsesCharacterStats ? m_stats.WalkSpeed : walkSpeed;
        public float RunSpeedNow => UsesCharacterStats ? m_stats.RunSpeed : runSpeed;
        public float JumpHeightNow => UsesCharacterStats ? m_stats.JumpHeight : jumpHeight;

        //A jump like the player's: straight up at the speed that reaches `height` under Jump Gravity, falling back down
        //onto `to` (which can be higher or lower), while moving steadily across to it
        private void StartJump(Vector3 to, float height, bool overLink) {
            if (height < 0f) height = JumpHeightNow;
            m_jumpFrom = transform.position;
            m_jumpTo = to;
            m_jumpOverLink = overLink;

            m_jumpPull = Mathf.Max(0.1f, Mathf.Abs(jumpGravity));
            //The top of the jump: Jump Height above the take-off, but always above the landing so it can get up there
            float top = Mathf.Max(m_jumpFrom.y + height, to.y + 0.1f);
            m_jumpUpSpeed = Mathf.Sqrt(2f * m_jumpPull * (top - m_jumpFrom.y));
            float timeUp = m_jumpUpSpeed / m_jumpPull;
            float timeDown = Mathf.Sqrt(2f * (top - to.y) / m_jumpPull);
            m_jumpTime = Mathf.Max(0.05f, timeUp + timeDown);

            m_jumpStart = Time.time;
            IsJumping = true;
            m_freeFalling = false;
            m_stopAfterJump = false;

            SetJumpAnimation(true);
            SendMessage("OnAIJump", this, SendMessageOptions.DontRequireReceiver);
            Trace?.AddEvent(AIEventType.Custom, "Jump");
            JumpStarted?.Invoke(this);
        }

        //One frame in the air
        private void UpdateJumpArc() {
            float elapsed = Mathf.Min(Time.time - m_jumpStart, m_jumpTime);
            float across = elapsed / m_jumpTime;

            Vector3 pos = Vector3.Lerp(m_jumpFrom, m_jumpTo, across);
            pos.y = m_jumpFrom.y + m_jumpUpSpeed * elapsed - 0.5f * m_jumpPull * elapsed * elapsed;
            transform.position = pos;

            Vector3 flat = m_jumpTo - m_jumpFrom;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f) FaceTowards(m_jumpTo);
            CurrentSpeed = flat.magnitude / m_jumpTime;

            if (!m_freeFalling && elapsed >= FallTimeout) {
                m_freeFalling = true;
                SetFreeFallAnimation(true);
            }

            if (elapsed >= m_jumpTime) {
                transform.position = m_jumpTo;
                FinishJump();
            }
        }

        private void FinishJump() {
            IsJumping = false;
            m_freeFalling = false;
            SetJumpAnimation(false);
            SetFreeFallAnimation(false);

            if (m_jumpOverLink) {
                if (m_nav != null && m_nav.enabled && m_nav.isOnOffMeshLink) m_nav.CompleteOffMeshLink();
            }
            else {
                //Back on the ground: movement components on again, standing on the NavMesh where it landed
                if (m_controller != null) m_controller.enabled = true;
                if (m_nav != null && !m_nav.enabled) {
                    m_nav.enabled = true;
                    m_nav.Warp(m_jumpTo - Vector3.up * m_nav.baseOffset);
                }
            }

            if (m_stopAfterJump && UsingNavMesh) m_nav.ResetPath();
            m_stopAfterJump = false;
            SendMessage("OnAILand", this, SendMessageOptions.DontRequireReceiver);
            Trace?.AddEvent(AIEventType.Custom, "Landed");
            Landed?.Invoke(this);
        }


        // --------BRAIN-------

        //Pauses or resumes the tree. Pausing interrupts whatever the tree was doing and stops moving.
        public void SetBrainPaused(bool paused) {
            if (paused == BrainPaused) return;
            BrainPaused = paused;
            if (paused) {
                Runner?.Root?.Abort();
                StopMoving();
            }
            Trace?.AddEvent(AIEventType.Custom, paused ? "Brain paused" : "Brain resumed");
        }

        //Starts the tree again from the top as if the agent had just spawned, e.g. after a respawn: whatever it was
        //doing stops (held inputs are let go), the blackboard is cleared, and it's back on its first waypoint.
        public void RestartTree() {
            SetBehaviorTree(behaviorTree);
            Trace?.AddEvent(AIEventType.Custom, "Tree restarted");
        }

        //Switches to another tree (or none) straight away, with a fresh blackboard.
        //E.g. giving a simulated player new instructions while playing.
        public void SetBehaviorTree(BehaviorTreeAsset tree) {
            Runner?.Dispose();
            Runner = null;
            behaviorTree = tree;
            StopMoving();
            WaypointIndex = 0;
            m_lastBranch = null;

            foreach (string key in new List<string>(Blackboard.Keys)) Blackboard.Remove(key);
            if (tree != null) Runner = new BehaviorTreeRunner(tree, this, Blackboard) { Trace = Trace };
            Trace?.AddEvent(AIEventType.Custom, $"Behavior tree: {(tree != null ? tree.name : "none")}");
        }


        // --------ANIMATION-------

        //A motor that moves the character some other way usually animates it too
        private bool DrivesAnimator => m_motor == null || m_motor.DrivesAnimator;

        private void SetupAnimator() {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null) return;

            m_speedHash = FindParameter(speedParameter, AnimatorControllerParameterType.Float);
            m_groundedHash = FindParameter(groundedParameter, AnimatorControllerParameterType.Bool);
            m_motionSpeedHash = FindParameter(motionSpeedParameter, AnimatorControllerParameterType.Float);
            m_freeFallHash = FindParameter(freeFallParameter, AnimatorControllerParameterType.Bool);
            m_jumpIsBool = true;
            m_jumpHash = FindParameter(jumpParameter, AnimatorControllerParameterType.Bool);
            if (m_jumpHash == 0) {
                m_jumpIsBool = false;
                m_jumpHash = FindParameter(jumpParameter, AnimatorControllerParameterType.Trigger);
            }
        }

        private void SetFreeFallAnimation(bool falling) {
            if (!DrivesAnimator || m_freeFallHash == 0 || animator == null || !animator.isActiveAndEnabled) return;
            animator.SetBool(m_freeFallHash, falling);
        }

        //Jump Parameter: a Bool is held true while in the air, a Trigger is fired at take-off
        private void SetJumpAnimation(bool jumping) {
            if (!DrivesAnimator || m_jumpHash == 0 || animator == null || !animator.isActiveAndEnabled) return;
            if (m_jumpIsBool) animator.SetBool(m_jumpHash, jumping);
            else if (jumping) animator.SetTrigger(m_jumpHash);
        }

        private int FindParameter(string parameterName, AnimatorControllerParameterType type) {
            if (string.IsNullOrEmpty(parameterName)) return 0;
            foreach (AnimatorControllerParameter p in animator.parameters) {
                if (p.name == parameterName && p.type == type) return p.nameHash;
            }
            return 0;
        }

        private void UpdateAnimator() {
            if (!DrivesAnimator) return;
            m_animSpeed = Mathf.Lerp(m_animSpeed, CurrentSpeed, Time.deltaTime * speedSmoothing);
            if (m_animSpeed < 0.01f) m_animSpeed = 0f;
            ApplyAnimator(!IsJumping && (m_controller == null || m_controller.isGrounded));
        }

        private void ApplyAnimator(bool grounded) {
            if (animator == null || animator.runtimeAnimatorController == null || !animator.isActiveAndEnabled) return;
            if (m_speedHash != 0) animator.SetFloat(m_speedHash, m_animSpeed);
            if (m_groundedHash != 0) animator.SetBool(m_groundedHash, grounded);
            if (m_motionSpeedHash != 0) animator.SetFloat(m_motionSpeedHash, 1f);
        }


        // --------DEBUG-------

        private void OnBlackboardChanged(string key, object oldValue, object newValue) {
            //Positions change every frame, so only log them appearing/disappearing
            bool continuous = oldValue is Vector3 && newValue is Vector3;
            if (continuous) return;

            string msg = newValue == null ? $"{key} removed"
                : $"{key} = {Blackboard.Format(newValue)}";
            Trace?.AddEvent(AIEventType.Blackboard, msg);
        }
    }
}
