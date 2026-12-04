using System.Collections;
using UnityEngine;
using MobControl.Combat;

namespace MobControl.Combat
{
    /// <summary>
    /// Handles procedural running gait, weapon recoil, muzzle flash, and visual dynamics
    /// for the Meshy AI Player Mob Soldier and Assault Rifle.
    /// </summary>
    public class PlayerMobVisualController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerRunnerController runner;
        [SerializeField] private Transform weaponTransform;
        [SerializeField] private Transform muzzleTransform;

        [Header("Gait Tuning")]
        [SerializeField] private float runBobFrequency = 11.0f;
        [SerializeField] private float runBobHeight = 0.048f;
        [SerializeField] private float runSwayAngle = 2.0f;
        [SerializeField] private float bankSpeed = 12.0f;

        [Header("Weapon Recoil")]
        [SerializeField] private float recoilDistance = 0.045f;
        [SerializeField] private float recoilRecoverySpeed = 22.0f;

        [Header("Procedural Running & Leg Walk Animation")]
        [SerializeField] private float walkSpeed = 7.8f;
        [SerializeField] private float maxThighAngle = 25.0f;
        [SerializeField] private float maxKneeBend = 32.0f;
        [SerializeField] private float maxFootPitch = 12.0f;

        private Transform leftUpLeg;
        private Transform rightUpLeg;
        private Transform leftLeg;
        private Transform rightLeg;
        private Transform leftFoot;
        private Transform rightFoot;
        private Animator anim;

        private float walkPhase = 0f;
        private float fireKick;
        private bool animDesynced;

        /// <summary>Level 1 "march and shoot": slower, steadier stride and a lighter bob than the sprint (1 = default).</summary>
        public static float StrideRateScale = 1f, BobScale = 1f;
        /// <summary>Animator playback speed for the run-and-shoot clip (Level 1 marches).</summary>
        public static float AnimSpeedScale = 1f;
        /// <summary>Level 2 after the stop line: the whole squad stands still and shoots (no walk / march cycle).</summary>
        public static bool HoldStill;
        private static readonly int H_IS_MOVING = Animator.StringToHash("isMoving");
        private int animMovingState = -1;
        private float nextAnimSearch, nextAnimResync;
        private float walkWeight = 0f;

        private Vector3 initialVisualPos;
        private Quaternion initialVisualRot;
        private Vector3 initialWeaponPos;
        private Quaternion initialWeaponRot;
        private float currentBank = 0f;
        private float lastX = 0f;
        private float weaponRecoilZ = 0f;
        private Light muzzleFlashLight;
        private static Material s_flashMat;
        private GameObject muzzleFlashVisual;

        public bool IsMoving
        {
            get
            {
                if (runner == null)
                {
                    runner = GetComponentInParent<PlayerRunnerController>();
                    if (runner == null) runner = PlayerRunnerController.Instance;
                }
                if (runner == null || runner.IsDead) return false;
                if (runner.IsBlocked) return false;
                if (HoldStill) return false;

                // 1. In stationary runner mode, the character runs forward in place as the road moves
                if (MobControl.Level.EndlessRoadManager.Instance != null && MobControl.Level.EndlessRoadManager.Instance.IsMoving)
                {
                    return true;
                }

                // 2. Active gameplay while not waiting for the initial start swipe
                if (runner.IsControllable && !runner.IsWaitingToStart)
                {
                    return true;
                }

                // 3. Forward motion in normal runner mode
                if (!runner.IsStationary && Mathf.Abs(runner.ForwardSpeed) > 0.1f)
                {
                    return true;
                }

                return false;
            }
        }

        public void Initialize(PlayerRunnerController runnerRef, Transform weaponRef, Transform muzzleRef)
        {
            runner = runnerRef;
            weaponTransform = weaponRef;
            muzzleTransform = muzzleRef;

            initialVisualPos = transform.localPosition;
            initialVisualRot = transform.localRotation;

            if (weaponTransform != null)
            {
                initialWeaponPos = weaponTransform.localPosition != Vector3.zero ? weaponTransform.localPosition : new Vector3(0.20f, 0.78f, 0.22f);
                initialWeaponRot = weaponTransform.localRotation;
            }

            // Create a small dynamic muzzle flash light at barrel tip
            if (muzzleTransform != null)
            {
                GameObject flashObj = new GameObject("MuzzleFlashLight");
                flashObj.transform.SetParent(muzzleTransform, false);
                flashObj.transform.localPosition = Vector3.zero;

                muzzleFlashLight = flashObj.AddComponent<Light>();
                muzzleFlashLight.type = LightType.Point;
                muzzleFlashLight.color = new Color(1.0f, 0.85f, 0.25f); // Golden amber muzzle burst
                muzzleFlashLight.range = 3.8f;
                muzzleFlashLight.intensity = 0f;
                muzzleFlashLight.enabled = false;

                // point light stays OFF: with a whole squad firing, dozens of these lit the helmets up like bulbs
                muzzleFlashLight.range = 0f;

                // Subtle realistic golden muzzle burst spark
                muzzleFlashVisual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                muzzleFlashVisual.name = "FlashBurst_Visual";
                muzzleFlashVisual.transform.SetParent(flashObj.transform, false);
                muzzleFlashVisual.transform.localScale = Vector3.one * 0.06f;
                Collider fc = muzzleFlashVisual.GetComponent<Collider>();
                if (fc != null) Destroy(fc);

                // one shared material for every soldier's flash (was a new one per soldier: no batching, never freed)
                if (s_flashMat == null)
                {
                    Shader flashShader = Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                    s_flashMat = new Material(flashShader) { color = new Color(1.0f, 0.92f, 0.40f, 0.95f) };
                }
                var fmr = muzzleFlashVisual.GetComponent<MeshRenderer>();
                if (fmr != null)
                {
                    fmr.sharedMaterial = s_flashMat;
                    fmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    fmr.receiveShadows = false;
                }
                muzzleFlashVisual.SetActive(false);
            }
        }

        private void Start()
        {
            // every soldier starts at a different point of the stride, so a squad never moves like one robot
            walkPhase = Random.Range(0f, Mathf.PI * 2f);
            if (runner == null)
            {
                runner = GetComponentInParent<PlayerRunnerController>();
            }
            if (anim == null)
            {
                anim = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
            }
            if (weaponTransform == null && runner != null)
            {
                weaponTransform = runner.transform.Find("AssaultRifle_Meshy");
            }
            if (weaponTransform != null)
            {
                if (initialWeaponPos == Vector3.zero || initialWeaponPos.sqrMagnitude < 0.01f)
                {
                    initialWeaponPos = weaponTransform.localPosition != Vector3.zero ? weaponTransform.localPosition : new Vector3(0.20f, 0.78f, 0.22f);
                }
                initialWeaponRot = weaponTransform.localRotation;
                if (muzzleTransform == null)
                {
                    muzzleTransform = weaponTransform.Find("MuzzleFirePoint");
                }
            }
            if (initialVisualPos == Vector3.zero && transform.localPosition != Vector3.zero)
            {
                initialVisualPos = transform.localPosition;
                initialVisualRot = transform.localRotation;
            }
            lastX = runner != null ? runner.transform.position.x : transform.position.x;
            FindLegBones();
        }

        private void FindLegBones()
        {
            var all = GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
            {
                string n = t.name;
                if (leftUpLeg == null && n.Contains("LeftUpLeg")) leftUpLeg = t;
                else if (rightUpLeg == null && n.Contains("RightUpLeg")) rightUpLeg = t;
                else if (leftLeg == null && (n.Contains("LeftLeg") && !n.Contains("UpLeg"))) leftLeg = t;
                else if (rightLeg == null && (n.Contains("RightLeg") && !n.Contains("UpLeg"))) rightLeg = t;
                else if (leftFoot == null && n.Contains("LeftFoot")) leftFoot = t;
                else if (rightFoot == null && n.Contains("RightFoot")) rightFoot = t;
            }
        }

        private void LateUpdate()
        {
            if (runner == null || runner.IsDead) return;

            if (leftUpLeg == null)
            {
                FindLegBones();
            }

            bool isMoving = IsMoving;
            walkWeight = Mathf.MoveTowards(walkWeight, isMoving ? 1.0f : 0.0f, Time.deltaTime * 6.0f);

            if (walkWeight > 0.001f)
            {
                walkPhase += Time.deltaTime * walkSpeed * StrideRateScale;

                Vector3 pitchAxis = runner != null ? runner.transform.right : transform.right;

                // Alternate left and right steps
                float leftCycle = Mathf.Sin(walkPhase);
                float rightCycle = -leftCycle;

                // Stride: Swing thigh forward (+) and backward (-)
                float leftThigh = leftCycle * maxThighAngle * walkWeight;
                float rightThigh = rightCycle * maxThighAngle * walkWeight;

                // Knee bend when the leg trails backward to take a step
                float leftKnee = Mathf.Clamp01(-leftCycle) * maxKneeBend * walkWeight;
                float rightKnee = Mathf.Clamp01(-rightCycle) * maxKneeBend * walkWeight;

                // Foot pitch so shoes stay aligned with the road surface
                float leftFootAngle = leftCycle * maxFootPitch * walkWeight;
                float rightFootAngle = rightCycle * maxFootPitch * walkWeight;

                if (leftUpLeg != null)
                {
                    leftUpLeg.rotation = Quaternion.AngleAxis(leftThigh, pitchAxis) * leftUpLeg.rotation;
                }
                if (rightUpLeg != null)
                {
                    rightUpLeg.rotation = Quaternion.AngleAxis(rightThigh, pitchAxis) * rightUpLeg.rotation;
                }
                if (leftLeg != null)
                {
                    leftLeg.rotation = Quaternion.AngleAxis(-leftKnee, pitchAxis) * leftLeg.rotation;
                }
                if (rightLeg != null)
                {
                    rightLeg.rotation = Quaternion.AngleAxis(-rightKnee, pitchAxis) * rightLeg.rotation;
                }
                if (leftFoot != null)
                {
                    leftFoot.rotation = Quaternion.AngleAxis(leftFootAngle, pitchAxis) * leftFoot.rotation;
                }
                if (rightFoot != null)
                {
                    rightFoot.rotation = Quaternion.AngleAxis(rightFootAngle, pitchAxis) * rightFoot.rotation;
                }
            }
        }

        private void Update()
        {
            if (runner == null) return;

            if (runner.IsDead)
            {
                HandleDeathPose();
                return;
            }

            bool isMoving = IsMoving;

            if (muzzleFlashT > 0f)
            {
                muzzleFlashT -= Time.deltaTime;
                if (muzzleFlashT <= 0f && muzzleFlashVisual != null) muzzleFlashVisual.SetActive(false);
            }

            if (anim == null && Time.time >= nextAnimSearch)
            {
                anim = GetComponent<Animator>();
                if (anim == null) anim = GetComponentInChildren<Animator>();   // (?? on UnityEngine.Object skipped the fake-null check)
                nextAnimSearch = Time.time + 1f;
            }
            if (anim != null)
            {
                int s = isMoving ? 1 : 0;
                // only on change (+ a cheap resync twice a second: Animator.Rebind on a new run resets the parameter)
                if (s != animMovingState || Time.time >= nextAnimResync)
                {
                    animMovingState = s;
                    nextAnimResync = Time.time + 0.5f;
                    anim.SetBool(H_IS_MOVING, isMoving);
                }
                if (anim.speed != AnimSpeedScale) anim.speed = AnimSpeedScale;
                if (!animDesynced && anim.isActiveAndEnabled && anim.runtimeAnimatorController != null)
                {
                    animDesynced = true;   // start the clip at a random point: no lock-step squad
                    anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, Random.value);
                }
            }

            // 0. No rifle in the pre-start FistFight (boxing) pose or while riding in a level intro: the gun hangs off
            //    the body root, not the hand, so it looked like it floated in the air (user). Back on at the swipe.
            UpdateGunVisible(!PreStartPose());

            // 1. Procedural Running Stride Bobbing & Natural Body Sway
            float bobY = 0f;
            float sway = 0f;

            if (walkWeight > 0.001f)
            {
                // Smooth sinusoidal footstep bobbing (2 bob peaks per full 2-step stride)
                bobY = Mathf.Abs(Mathf.Sin(walkPhase)) * runBobHeight * BobScale * walkWeight;
                sway = Mathf.Sin(walkPhase) * runSwayAngle * BobScale * walkWeight;
            }

            // 2. Lateral Lane-Change Banking
            float currentX = runner.transform.position.x;
            float deltaX = (currentX - lastX) / Mathf.Max(Time.deltaTime, 0.001f);
            lastX = currentX;

            float targetBank = Mathf.Clamp(-deltaX * 3.5f, -12f, 12f);
            currentBank = Mathf.Lerp(currentBank, targetBank, Time.deltaTime * bankSpeed);

            transform.localPosition = initialVisualPos + new Vector3(0f, bobY, 0f);
            // shoulder kick on every shot: the soldier rocks back a touch and settles (reads as real firing)
            fireKick = Mathf.MoveTowards(fireKick, 0f, Time.deltaTime * 9f);
            transform.localRotation = initialVisualRot * Quaternion.Euler((isMoving ? 4f : 0f) - fireKick * 3.5f, sway, currentBank);
            transform.localPosition += new Vector3(0f, 0f, -fireKick * 0.03f);

            // 3. Smooth Weapon Recoil Recovery
            if (weaponTransform != null)
            {
                if (initialWeaponPos == Vector3.zero || initialWeaponPos.sqrMagnitude < 0.01f)
                {
                    initialWeaponPos = new Vector3(0.20f, 0.78f, 0.22f);
                }
                if (weaponRecoilZ < 0f)
                {
                    weaponRecoilZ = Mathf.MoveTowards(weaponRecoilZ, 0f, Time.deltaTime * recoilRecoverySpeed);
                }
                weaponTransform.localPosition = initialWeaponPos + new Vector3(0f, 0f, weaponRecoilZ);
            }
        }

        private Renderer[] gunRends;
        private Transform gunRendsOf;
        private bool gunShown = true;

        /// <summary>Before the level is started by the swipe (boxing idle) or during a level intro cinematic.</summary>
        private static bool PreStartPose()
        {
            if (MobControl.UI.ZombieRunnerUIManager.IntroPlaying) return true;
            var ui = MobControl.UI.ZombieRunnerUIManager.Instance;
            return ui != null && ui.IsWaitingForFirstSwipe;
        }

        private void UpdateGunVisible(bool show)
        {
            if (weaponTransform == null) return;
            if (gunRendsOf != weaponTransform)
            {
                // the rifle's own meshes (not the muzzle flash, which has its own on/off)
                var all = weaponTransform.GetComponentsInChildren<Renderer>(true);
                int n = 0;
                for (int i = 0; i < all.Length; i++)
                    if (muzzleTransform == null || !all[i].transform.IsChildOf(muzzleTransform)) all[n++] = all[i];
                System.Array.Resize(ref all, n);
                gunRends = all;
                gunRendsOf = weaponTransform;
                gunShown = !show;   // force the first apply
            }
            // while hidden it is re-applied every frame (intros like Level 4's heli drop switch every renderer back on)
            if (show && gunShown) return;
            gunShown = show;
            for (int i = 0; i < gunRends.Length; i++) if (gunRends[i] != null) gunRends[i].enabled = show;
        }

        /// <summary>
        /// Triggered whenever the assault rifle discharges a bullet.
        /// </summary>
        public void TriggerWeaponFire()
        {
            weaponRecoilZ = -recoilDistance;
            fireKick = 1f;

            // muzzle flash on a timer (was StopAllCoroutines + a new coroutine and WaitForSeconds every shot)
            if (muzzleFlashVisual != null && gameObject.activeInHierarchy)
            {
                if (muzzleFlashLight != null) muzzleFlashLight.enabled = false;   // no dynamic light (made the soldiers glow)
                if (!muzzleFlashVisual.activeSelf) muzzleFlashVisual.SetActive(true);
                muzzleFlashT = 0.045f;
            }
        }

        private float muzzleFlashT;

        private IEnumerator MuzzleFlashRoutine()
        {
            if (muzzleFlashLight != null)
            {
                muzzleFlashLight.enabled = false;   // no dynamic light (made the soldiers glow)
            }
            if (muzzleFlashVisual != null) muzzleFlashVisual.SetActive(true);

            yield return new WaitForSeconds(0.045f);

            if (muzzleFlashLight != null)
            {
                muzzleFlashLight.intensity = 0f;
                muzzleFlashLight.enabled = false;
            }
            if (muzzleFlashVisual != null) muzzleFlashVisual.SetActive(false);
        }

        /// <summary>Snaps the soldier back upright after a revive (undoes the death slump).</summary>
        public void ResetDeathPose()
        {
            transform.localPosition = initialVisualPos;
            transform.localRotation = initialVisualRot;
        }

        private void HandleDeathPose()
        {
            transform.localPosition = Vector3.Lerp(transform.localPosition, initialVisualPos + new Vector3(0f, -0.4f, -0.3f), Time.deltaTime * 6f);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.Euler(-65f, 10f, 25f), Time.deltaTime * 6f);
        }
    }
}
