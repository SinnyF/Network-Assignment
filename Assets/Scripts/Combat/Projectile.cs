using System;
using NUnit.Framework.Constraints;
using UnityEngine;

namespace NetworkTankArena.Combat
{
    [DisallowMultipleComponent]
    public sealed class Projectile : MonoBehaviour
    {
        private bool initialized;
        private bool externallyDriven;
        private int creationFrame;
        private GameObject source;
        private Transform owner;
        private float speed;
        private float radius;
        private float lifetime;
        private int damage;
        private LayerMask hitMask;
        private Rigidbody physicsBody;
        private bool clientside = false;

        public Vector3 Position { get; private set; }
        public Vector3 Direction { get; private set; }
        public float Age { get; private set; }
        public bool IsTerminal { get; private set; }
        internal bool IsInitialized => initialized;
        
        public Vector3 Velocity => Direction * speed;
        
        //Physics
        [SerializeField] private bool usePhysics = true;
        public bool UsePhysics => usePhysics;
        private int bounceCount = 0;
        private int maxBounceCount = 3;

        // The network adapter owns stepping and destruction; the local prefab keeps its old adapter.
        internal void UseExternalDriver() => externallyDriven = true;

        internal bool HasPhysicsShape => GetComponentInParent<Rigidbody>() != null ||
            GetComponentInParent<Collider>() != null || GetComponentsInChildren<Rigidbody>(true).Length != 0 ||
            GetComponentsInChildren<Collider>(true).Length != 0;

        /// <summary>Called once, after weapon launch clearance. Tuning and pose are copied for this shot.</summary>
        public bool Initialize(FiringPose pose, GameObject firingTank, float projectileSpeed, float projectileRadius,
            float projectileLifetime, int projectileDamage, LayerMask mask)
        {
            //Don't reject colliders when using physics
            if (initialized || IsTerminal || !isActiveAndEnabled || firingTank == null || !pose.IsValid ||
                (HasPhysicsShape && !UsePhysics) ||(!HasPhysicsShape && UsePhysics)|| !CombatValidation.IsValidShot(projectileSpeed, projectileRadius,
                    projectileLifetime, projectileDamage, mask))
                return false;
            
            source = firingTank;
            owner = firingTank.transform;
            speed = projectileSpeed;
            radius = projectileRadius;
            lifetime = projectileLifetime;
            damage = projectileDamage;
            hitMask = mask;
            Position = pose.Origin;
            Direction = pose.Forward;
            Age = 0f;
            creationFrame = Time.frameCount;
            initialized = true;
            transform.SetPositionAndRotation(Position, Quaternion.LookRotation(Direction, Vector3.up));
            //Couldn't figure out a better way to have both physical and non physical shots valid, its also a bit late
            if (UsePhysics && TryGetComponent(out Rigidbody rb))
            {
                physicsBody = rb;
                rb.linearVelocity = Direction * projectileSpeed;
                Physics.IgnoreCollision(GetComponent<Collider>(), source.GetComponent<Collider>());
            }
            else if(UsePhysics && !TryGetComponent(out rb))
                return false;
            return true;
        }

        private void LateUpdate()
        {
            if(!UsePhysics)
                SimulateLocalFrame(Time.frameCount, Time.deltaTime);
        }

        internal void SimulateLocalFrame(int currentFrame, float deltaTime)
        {
            // Enforce next-frame travel regardless of when Unity first calls this component's adapter.
            if (!externallyDriven && currentFrame != creationFrame)
                Simulate(deltaTime);
        }

        /// <summary>One explicit gameplay step. The local adapter skips the creation frame.</summary>
        public void Simulate(float deltaTime)
        {
            if (!initialized || IsTerminal || !isActiveAndEnabled ||
                !CombatValidation.IsFinite(deltaTime) || deltaTime <= 0f)
                return;

            float remainingTime = lifetime - Age;
            float stepTime = Mathf.Min(deltaTime, remainingTime);
            float distance = speed * stepTime;
            if (ProjectileCollision.TryFindHit(Position, Direction, distance, radius, hitMask, owner, out var hit))
            {
                Position += Direction * hit.Distance;
                Age += stepTime * (distance > 0f ? hit.Distance / distance : 0f);
                transform.position = Position;
                IsTerminal = true;
                try
                {
                    ProjectileCollision.DeliverDamage(hit.Collider, damage, source);
                }
                finally
                {
                    Remove();
                }
                return;
            }

            Position += Direction * distance;
            Age = stepTime >= remainingTime ? lifetime : Age + stepTime;
            transform.position = Position;
            if (Age >= lifetime)
            {
                IsTerminal = true;
                Remove();
            }
        }

        private void Remove()
        {
            // EditMode tests retain the terminal instance for assertions and destroy it in teardown.
            if (!externallyDriven && Application.isPlaying)
                Destroy(gameObject);
        }
        //Mooore Physics
        private void OnCollisionEnter(Collision collision)
        {
            if (!clientside && collision.collider.GetComponentInParent<IDamageable>() !=  null)
            {
                IsTerminal = true;
                ProjectileCollision.DeliverDamage(collision.collider, damage, source);
                Remove();
            }
            else if(++bounceCount >= maxBounceCount)
            {
                IsTerminal = true;
                Remove();
            }
        }

        public void InitializeVisualOnly(Vector3 pos, Vector3 vel)
        {
            Position = pos;
            Direction = vel.normalized;
            clientside = true;
            transform.SetPositionAndRotation(Position, Quaternion.LookRotation(Direction, Vector3.up));
            if (TryGetComponent(out Rigidbody rb))
            {
                physicsBody = rb;
                rb.linearVelocity = vel;
            }
        }

        private void FixedUpdate()
        {
            if (usePhysics)
            {
                Age += Time.fixedDeltaTime;
                if(Age >= lifetime)
                    IsTerminal = true;
            }
        }
    }
}
