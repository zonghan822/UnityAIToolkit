using System;
using UnityEngine;

namespace AIToolkit.Demo {

    //Hit points for the utility demo's player and soldier
    public class DemoHealth : MonoBehaviour {
        [Min(1)] public int maxHealth = 10;

        public int Current { get; private set; }
        public float Fraction => maxHealth > 0 ? (float)Current / maxHealth : 0f;
        public bool IsDead => Current <= 0;
        public bool IsFull => Current >= maxHealth;
        //The way the last hit was travelling (zero if unknown), read it in Damaged
        public Vector3 LastHitDirection { get; private set; }

        public event Action Damaged;
        public event Action Died;

        private void Awake() => Current = maxHealth;

        public void TakeDamage(int amount, Vector3 hitDirection = default) {
            if (IsDead || amount <= 0) return;
            LastHitDirection = hitDirection;
            Current = Mathf.Max(0, Current - amount);
            Damaged?.Invoke();
            if (IsDead) Died?.Invoke();
        }

        public void Heal(int amount) => Current = Mathf.Min(maxHealth, Current + Mathf.Max(0, amount));

        public void ResetHealth() => Current = maxHealth;
    }
}
