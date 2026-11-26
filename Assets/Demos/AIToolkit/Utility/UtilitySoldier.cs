using System.Collections;
using UnityEngine;

namespace AIToolkit.Demo {

    //The utility demo's soldier: what its behavior tree can't do on its own. It shoots when Attack Target sends
    //OnAIAttack, reloads on OnAIReload (from a Send Message node), and gives the tree's Utility Scores three inputs:
    //  "Health %"           its health, 0-1
    //  "Ammo %"             bullets left in the magazine, 0-1
    //  "Health Pack Ready"  1 while the health pack can be picked up, else 0
    //  "Pack Distance"      metres to the health pack
    //It also writes the pack's position to the blackboard ("HealthPack") for the Heal option to walk to, and shows
    //every option's live score above its head.
    [RequireComponent(typeof(AIAgent), typeof(DemoHealth))]
    public class UtilitySoldier : MonoBehaviour {
        public const string HealthInput = "Health %";
        public const string AmmoInput = "Ammo %";
        public const string PackInput = "Health Pack Ready";
        public const string PackDistanceInput = "Pack Distance";
        public const string PackKey = "HealthPack";

        [Header("Gun")]
        [Min(1)] public int magazine = 6;
        [Min(0.1f)] public float reloadTime = 1.5f;
        public float projectileSpeed = 22f;
        [Min(1)] public int damage = 1;
        public Transform firePoint;

        [Header("World")]
        public DemoHealthPack healthPack;
        [Min(0f)] public float respawnDelay = 2.5f;

        public int Ammo { get; private set; }
        public bool Reloading { get; private set; }
        public int TimesDowned { get; private set; }

        private AIAgent m_agent;
        private DemoHealth m_health;
        private Vector3 m_spawnPosition;
        private Quaternion m_spawnRotation;
        private Coroutine m_reload;
        private GUIStyle m_label;

        //Statics survive Play with domain reload off; registering again just replaces them
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]   // also while editing, so the Behavior Editor's Key dropdown lists them
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterInputs() {
            UtilityInputs.Register(HealthInput, agent => agent.TryGetComponent(out DemoHealth h) ? h.Fraction : 1f);
            UtilityInputs.Register(AmmoInput, agent => agent.TryGetComponent(out UtilitySoldier s) ? (float)s.Ammo / s.magazine : 1f);
            UtilityInputs.Register(PackInput, agent => agent.TryGetComponent(out UtilitySoldier s) && s.healthPack != null && s.healthPack.Ready ? 1f : 0f);
            UtilityInputs.Register(PackDistanceInput, agent => agent.TryGetComponent(out UtilitySoldier s) ? s.DistanceToPack : float.MaxValue);
        }

        //Metres to the health pack along the ground (very far when there is none)
        public float DistanceToPack {
            get {
                if (healthPack == null) return float.MaxValue;
                Vector3 d = healthPack.transform.position - transform.position;
                d.y = 0f;
                return d.magnitude;
            }
        }

        private void Awake() {
            m_agent = GetComponent<AIAgent>();
            m_health = GetComponent<DemoHealth>();
            m_spawnPosition = transform.position;
            m_spawnRotation = transform.rotation;
            Ammo = magazine;
            m_health.Died += OnDied;
        }

        private void Start() => RememberHealthPack();

        //The Heal option walks to this (cleared whenever the tree restarts, so set again then)
        private void RememberHealthPack() {
            if (healthPack != null) m_agent.Blackboard.Set(PackKey, healthPack.transform.position);
        }


        // --------CALLED BY THE BEHAVIOR TREE-------

        //Attack Target (Send To: Self)
        private void OnAIAttack(AIAgent agent) {
            if (Reloading || Ammo <= 0 || agent.Target == null || m_health.IsDead) return;
            Ammo--;

            Vector3 from = firePoint != null ? firePoint.position : transform.position + Vector3.up * 1.4f;
            DemoProjectile.Spawn(gameObject, from, agent.TargetAimPoint - from, projectileSpeed, damage, new Color(1f, 0.35f, 0.2f));
        }

        //Send Message "OnAIReload"
        private void OnAIReload() {
            if (Reloading || Ammo >= magazine || m_health.IsDead) return;
            m_reload = StartCoroutine(Reload());
        }

        private IEnumerator Reload() {
            Reloading = true;
            yield return new WaitForSeconds(reloadTime);
            Ammo = magazine;
            Reloading = false;
            m_reload = null;
        }


        // --------DOWNED AND BACK-------

        private void OnDied() {
            TimesDowned++;
            StartCoroutine(Respawn());
        }

        private IEnumerator Respawn() {
            SetAlive(false);
            yield return new WaitForSeconds(respawnDelay);
            ResetSoldier();
        }

        //Back at the start with full health and ammo, deciding from scratch
        public void ResetSoldier() {
            StopAllCoroutines();
            m_reload = null;
            Reloading = false;
            Ammo = magazine;
            m_health.ResetHealth();

            var nav = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav != null && nav.enabled) nav.Warp(m_spawnPosition);
            else transform.position = m_spawnPosition;
            transform.rotation = m_spawnRotation;

            SetAlive(true);
            m_agent.RestartTree();
            RememberHealthPack();
        }

        private void SetAlive(bool alive) {
            if (!alive) m_agent.StopMoving();
            m_agent.enabled = alive;
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = alive;
            foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = alive;
        }


        // --------LABEL-------

        //Health, ammo and every option's live score above the soldier, the chosen one marked
        private void OnGUI() {
            Camera cam = Camera.main;
            if (cam == null || m_health.IsDead) return;
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.4f);
            if (screen.z < 0f) return;

            if (m_label == null) m_label = new GUIStyle(GUI.skin.box) { richText = true, alignment = TextAnchor.UpperLeft, fontSize = 13 };

            var text = new System.Text.StringBuilder();
            text.Append($"<b>HP {m_health.Current}/{m_health.maxHealth}   Ammo {(Reloading ? "reloading" : $"{Ammo}/{magazine}")}</b>");

            UtilitySelector selector = FindSelector();
            if (selector != null) {
                for (int i = 0; i < selector.children.Count; i++) {
                    string option = selector.children[i] is UtilityScore score ? score.OptionName : selector.children[i].DisplayName;
                    bool chosen = selector.CurrentIndex == i && selector.state == NodeState.Running;
                    string line = $"{option,-12} {selector.ScoreOf(i):0.00}";
                    text.Append(chosen ? $"\n<color=#7CFC00><b>▶ {line}</b></color>" : $"\n   {line}");
                }
            }

            Vector2 size = m_label.CalcSize(new GUIContent(text.ToString()));
            GUI.Box(new Rect(screen.x - size.x * 0.5f, Screen.height - screen.y - size.y, size.x, size.y), text.ToString(), m_label);
        }

        private UtilitySelector FindSelector() {
            if (m_agent.Runner == null) return null;
            foreach (BTNode node in m_agent.Runner.Nodes) {
                if (node is UtilitySelector selector) return selector;
            }
            return null;
        }
    }
}
