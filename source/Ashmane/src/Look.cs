using System.Linq;
using System.Collections.Generic;
using RoR2;
using UnityEngine;

namespace Ashmane
{
    /// <summary>Sits on the character model: decides which of the two shapes is visible, and keeps the flames burning in the skin's colour.</summary>
    public class AshmaneLook : MonoBehaviour
    {
        public BeastAnimator beast;
        public Renderer knight, glaive;
        /// <summary>In the lobby the beast sits beside the knight instead of replacing it.</summary>
        public bool companion;
        [System.NonSerialized] public bool beastForm, glaiveAway;
        /// <summary>Seconds of an Ashen Roll still to show, and how long it takes in total.</summary>
        [System.NonSerialized] public float roll, rollLength = 1f;
        /// <summary>The throwing stance holds until this time.</summary>
        [System.NonSerialized] public float aimUntil = -1f;

        CharacterModel model;
        internal bool SpellsVisible => !model || (model.invisibilityCount == 0 && model.visibility >= VisibilityLevel.Revealed);
        ModelSkinController skins;
        readonly List<(ParticleSystem fx, bool beast, float rate)> flames = new List<(ParticleSystem, bool, float)>();
        int element = -1;
        float displayTimer, flareUntil;
        readonly Dictionary<GameObject, Worn> worn = new Dictionary<GameObject, Worn>();
        readonly List<GameObject> gone = new List<GameObject>();
        class Worn { public Renderer[] renderers; public Transform parent; public Vector3 pos, scale; public Quaternion rot; public bool? beast; }
        Sweep blade, shiftSweep;

        Transform hips, stomach, chest, neck;
        readonly Transform[][] arms = new Transform[2][];
        readonly Transform[] clavicles = new Transform[2];
        Transform[] thighs, calves;
        const float weaponHandSign = 1f;

        // Locomotion & airborne kinematics (multiplayer-safe, frame-rate independent)
        bool kinInit, wasGrounded = true;
        Vector3 prevBodyPos, smoothHorizVel, smoothAccel;
        float prevYaw, yawRate, prevVelY, airTime, lastAirVelY, idleTime;
        float landTimer = 9f, landStrength, jumpStretch, lunge;
        float leanRoll, leanPitch, airPitch, airTuck;
        // Extra jumps lead with the other knee each time. Long falls let the blade trail until the ground comes up.
        int lastJumps, leadLeg; float kickAge = 9f, airLow, kickSize, fallHold, groundNear, braid;
        Transform hair; Quaternion hairRest; bool hairFree;

        // Dodge roll internal state (prevents snap on entry, exit, and roll-jump cancel)
        bool rolling, rollAborting;
        float prevRollField, rollElapsed, rollDuration = .48f;
        float rollAngle, rollTuck;
        float rollAbortElapsed, rollAbortStartAngle, rollAbortTargetAngle, rollAbortStartTuck;

        // Javelin stance, kinematic whip release, and catch recoil
        float stance, aimHoldTime, releasedAt = -9f, catchReturn;
        bool wasGlaiveAway, lowering;
        Vector3 catchBlade = Vector3.up;
        float catchReach, catchRecoilTimer = 9f;
        Vector3 catchDir = Vector3.forward;
        internal FlyingGlaive flying;

        // Glaive swing procedural overlay (smoothed across chained cuts)
        int swingStep;
        bool swingFullBody;
        float swingElapsed, swingDuration;
        Cuts.Key[] cutPath; Vector3 cutNormal; float cutReleased, hitAge = 9f, armSpan = .6f;
        bool cutFromShift;
        float curSwingHipYaw, curSwingTorsoYaw, curSwingPitch, curSwingDrop;

        public void Release()
        {
            releasedAt = Time.time;
            catchReturn = 1f;
            lowering = false;
        }

        /// <summary>Called when a strike with the glaive starts. The pose and the trail both follow its clock. Coming out of the beast, the blade is already overhead and falling.</summary>
        public void OnSwing(int step, float duration, bool fullBody, bool falling = false)
        {
            if (flying) flying.Arrive();
            swingStep = step;
            swingDuration = Mathf.Max(duration, .05f);
            swingElapsed = falling ? .10f * swingDuration : 0f;
            swingFullBody = fullBody;
            cutFromShift = falling; cutReleased = 0f; hitAge = 9f;

            var keys = Cuts.all[step];
            cutPath = new Cuts.Key[keys.Length]; System.Array.Copy(keys, cutPath, keys.Length);
            if (falling) { cutPath[0] = keys[1]; cutPath[0].t = 0f; }
            else if (glaive && chest && !beastForm && !companion)
            {
                // Start from wherever the last strike left the blade.
                var g = glaive.transform; var q = Quaternion.Inverse(Facing());
                Vector3 hand = q * (g.position + g.up * GripHeight - chest.position) / Mathf.Max(armSpan, .1f);
                if (hand.sqrMagnitude < 4f) { cutPath[0].hand = hand; cutPath[0].blade = q * g.up; }
            }
            cutNormal = Vector3.Cross(keys[1].blade, keys[2].blade).normalized;

            if (!blade) blade = Sweep.Create(transform, "AshmaneBladeTrail");
            var path = cutPath; var span = Cuts.strike[step];
            bool heavy = step >= 3;
            float reach = heavy ? 2.02f : 1.83f;
            var normal = cutNormal;
            blade.Strike((int lane, float t, float lead, out Vector3 a, out Vector3 b) =>
            {
                Cuts.Sample(path, t, out var hand, out var along);
                var f = Facing(); Vector3 grip = chest.position + f * (hand * armSpan), dir = f * along;
                // Full width in the middle of the cut, a point at either end.
                float mid = Mathf.Sin(Mathf.InverseLerp(span.x, span.y, t) * Mathf.PI), tip = 1.25f + (reach - 1.25f) * Mathf.Sqrt(mid);
                if (lane == 0) { a = grip + dir * Mathf.Lerp(1.1f, .55f, mid); b = grip + dir * tip; return; }
                // From behind, a sheet in the plane of the cut is only a line. The edge gets a thickness of its own.
                Vector3 centre = grip + dir * (tip * .8f), across = f * normal * ((heavy ? .36f : .3f) * mid);
                a = centre - across; b = centre + across;
            }, 2, Element, swingDuration, span.x, span.y, heavy ? .86f : .76f, heavy ? 1.85f : 1.55f);
            blade.Tick(swingElapsed);
        }

        /// <summary>The blade bites for a moment when it meets something. A miss runs straight through.</summary>
        public void OnHit() { if (hitAge > swingDuration) hitAge = 0f; }

        /// <summary>Two flame arcs trace the shape change and leave the silhouette visible.</summary>
        public void ShiftSweeps(bool toBeast)
        {
            if (!shiftSweep) shiftSweep = Sweep.Create(transform, "AshmaneShiftTrail");
            shiftSweep.Strike((int lane, float t, float lead, out Vector3 a, out Vector3 b) =>
            {
                float side = lane == 0 ? -1f : 1f, u = Mathf.InverseLerp(0f, .6f, t), turn = Mathf.Lerp(toBeast ? 150f : 20f, toBeast ? 25f : 140f, u) * Mathf.Deg2Rad;
                float radius = Mathf.Lerp(.8f, 2.65f, u), high = Mathf.Lerp(toBeast ? 1.85f : .42f, toBeast ? .4f : 2.1f, u), width = .36f * Mathf.Sin(u * Mathf.PI);
                Vector3 p = transform.position + Facing() * new Vector3(side * Mathf.Sin(turn) * radius, high, Mathf.Cos(turn) * radius);
                a = p - Vector3.up * width; b = p + Vector3.up * width;
            }, 2, Element, .42f, 0f, .6f, 1f, 1.55f);
        }

        /// <summary>The mane burns higher for a moment.</summary>
        public void Flare(float seconds) => flareUntil = Time.time + seconds;
        /// <summary>Out of a Wraith Step the body is already leaning into the run.</summary>
        public void Lunge() => lunge = 1f;

        Quaternion Facing() => Quaternion.LookRotation(FlatSafe(transform.forward, Vector3.forward), Vector3.up);
        /// <summary>Where the returning glaive has to be at the catch.</summary>
        internal Transform Palm => glaive.transform;

        void Awake()
        {
            model = GetComponent<CharacterModel>();
            skins = GetComponent<ModelSkinController>();
            hips = Build.Child(transform, "base");
            stomach = Build.Child(transform, "stomach");
            chest = Build.Child(transform, "chest");
            neck = Build.Child(transform, "neck");
            Transform Leg(string a, string b) => Build.Child(transform, a) ?? Build.Child(transform, b);
            thighs = new[] { Leg("thigh.l", "upper_leg.l"), Leg("thigh.r", "upper_leg.r") };
            calves = new[] { Leg("calf.l", "lower_leg.l"), Leg("calf.r", "lower_leg.r") };
            for (int i = 0; i < 2; i++)
            {
                string s = i == 0 ? ".r" : ".l";
                clavicles[i] = Build.Child(transform, "clavicle" + s);
                arms[i] = new[]
                {
                    Build.Child(transform, "upper_arm" + s),
                    Build.Child(transform, "lower_arm" + s),
                    Build.Child(transform, "hand" + s)
                };
            }
            hair = Build.Child(transform, "JiggleHair");
            if (hair) { hairRest = hair.localRotation; hairFree = !GetComponentsInChildren<MonoBehaviour>(true).Any(b => b && b.GetType().Name == "DynamicBone"); }
            Show();
        }

        public int Element => skins && skins.currentSkinIndex == 1 ? 1 : 0;

        public void Show()
        {
            if (knight) knight.forceRenderingOff = beastForm;
            if (glaive) glaive.forceRenderingOff = beastForm || glaiveAway;
            if (beast && beast.skin) beast.skin.forceRenderingOff = !(beastForm || companion);
            if (blade && beastForm) blade.Stop();
            displayTimer = 0f;
            if (!companion && model && model.parentedPrefabDisplays != null) Dress();
        }

        void Kindle()
        {
            element = Element;
            foreach (var f in flames) if (f.fx) Destroy(f.fx.gameObject);
            flames.Clear();
            void Add(Transform at, bool isBeast, float size, float rate, float radius, Vector3 offset = default)
            {
                if (at) flames.Add((Vfx.Flame(at, element, size, rate, radius, offset), isBeast, rate));
            }
            if (beast)
            {
                Add(beast.Bone("neck1"), true, .24f, 46f, .5f);
                Add(beast.Bone("tail6"), true, .22f, 30f, .1f);
            }
            if (glaive)
            {
                Add(glaive.transform, false, .16f, 24f, .16f, new Vector3(0f, 1.1f, 0f));
                // A small ember where the hands are, so the weapon can be found against a dark stage.
                Add(glaive.transform, false, .07f, 9f, .03f, new Vector3(0f, GripHeight + .12f, 0f));
            }
        }

        void Update()
        {
            if (element != Element) Kindle();
            bool hidden = model && (model.invisibilityCount > 0 || model.visibility < VisibilityLevel.Revealed);
            foreach (var f in flames)
            {
                if (!f.fx) continue;
                bool on = !hidden && (f.beast ? beastForm || companion : !beastForm && !glaiveAway);
                var e = f.fx.emission;
                e.rateOverTime = on ? f.rate * (Time.time < flareUntil ? 2.6f : 1f) : 0f;
            }
            if (companion || (displayTimer -= Time.deltaTime) > 0f || !model) return;
            displayTimer = .25f;
            Dress();
        }

        /// <summary>Items sit on the knight. The few that suit it move over to the cat; the rest stay hidden until the knight is back. Each display is looked through once, when it appears.</summary>
        void Dress()
        {
            foreach (var d in model.parentedPrefabDisplays)
            {
                if (!d.instance) continue;
                if (!worn.TryGetValue(d.instance, out var w))
                {
                    var t = d.instance.transform;
                    worn[d.instance] = w = new Worn { renderers = d.instance.GetComponentsInChildren<Renderer>(true), parent = t.parent, pos = t.localPosition, rot = t.localRotation, scale = t.localScale };
                }
                if (w.beast == beastForm) continue;
                w.beast = beastForm;
                bool moves = Items.OnBeast(d.itemIndex, out var at) && beast;
                if (moves)
                {
                    var t = d.instance.transform;
                    t.SetParent(beastForm ? beast.Bone(at.bone) : w.parent, false);
                    t.localPosition = beastForm ? at.pos : w.pos; t.localRotation = beastForm ? Quaternion.Euler(at.turn) : w.rot; t.localScale = beastForm ? Vector3.one * at.size : w.scale;
                }
                foreach (var r in w.renderers) if (r) r.forceRenderingOff = beastForm && !moves;
            }
            gone.Clear();
            foreach (var k in worn.Keys) if (!k) gone.Add(k);
            foreach (var k in gone) worn.Remove(k);
        }

        /// <summary>The rig animates its weapon as a bone of its own and lets the hands follow, so posing an arm leaves the glaive behind. This puts it into the throwing hand, pointing the given way.</summary>
        void Carry(Vector3 along, float w, Vector3 edge = default)
        {
            if (w <= 0f) return;
            var g = glaive.transform; var hand = arms[0][2];
            Vector3 palm = knuckle ? Vector3.Lerp(hand.position, knuckle.position, .8f) + palmOffset : hand.position;
            Vector3 from = g.position + g.up * GripHeight; Vector3 flat = Vector3.ProjectOnPlane(edge, along);
            Quaternion turned = flat.sqrMagnitude > 1e-3f ? Quaternion.LookRotation(flat, along) : SafeFromTo(g.up, along) * g.rotation;
            g.rotation = Quaternion.Slerp(g.rotation, turned, w);
            g.position = Vector3.Lerp(from, palm, w) - g.up * GripHeight;
        }
        const float GripHeight = .3f;

        /// <summary>Closes a hand around the shaft, little finger towards the given end. Overhand for a throw that is the blade, for a cut it is the butt.</summary>
        void Grip(Vector3 along, float w, int arm = 0)
        {
            var hand = arms[arm][2]; string side = arm == 0 ? ".r" : ".l"; var root = arm == 0 ? knuckle : offKnuckle;
            var all = fingers[arm] ?? (fingers[arm] = hand.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("finger") && t.name.EndsWith(side) && !t.name.Contains("IK")).OrderBy(t => t.name, System.StringComparer.Ordinal).ToArray());
            if (w <= 0f || !root || all.Length < 4) return;
            Transform first = all[0], last = null;
            foreach (var f in all) if (f.name.Contains(".1.")) last = f;
            if (!last || first == last) return;

            Vector3 reach = (root.position - hand.position).normalized, across = last.position - first.position;
            across = Vector3.ProjectOnPlane(across, reach).normalized;
            Vector3 forearm = Vector3.ProjectOnPlane(hand.position - arms[arm][1].position, along);
            if (across.sqrMagnitude < .5f || forearm.sqrMagnitude < 1e-6f) return;
            var turn = Quaternion.LookRotation(along, forearm) * Quaternion.Inverse(Quaternion.LookRotation(across, reach));
            hand.rotation = Quaternion.Slerp(hand.rotation, turn * hand.rotation, w);

            reach = (root.position - hand.position).normalized; across = Vector3.ProjectOnPlane(last.position - first.position, reach).normalized;
            Vector3 palm = Vector3.Cross(across, reach) * (arm == 0 ? 1f : -1f), axis = Vector3.Cross(reach, palm);
            foreach (var f in all) if (f) Turn(f, 62f * w, axis);
            if (arm == 0) palmOffset = palm * (.3f * Vector3.Distance(root.position, hand.position) * w);
        }
        readonly Transform[][] fingers = new Transform[2][];
        Transform offKnuckle;
        Vector3 palmOffset;
        Transform knuckle;

        void ResetState()
        {
            kinInit = false;
            rolling = false;
            rollAborting = false;
            rollAngle = 0f;
            rollTuck = 0f;
            prevRollField = 0f;
            stance = 0f;
            aimHoldTime = 0f;
            catchReturn = 0f;
            catchReach = 0f;
            catchRecoilTimer = 9f;
            wasGlaiveAway = false;
            swingStep = 0;
            curSwingHipYaw = curSwingTorsoYaw = curSwingPitch = curSwingDrop = 0f;
            leanRoll = leanPitch = airPitch = airTuck = 0f;
            landTimer = 9f;
            landStrength = 0f;
            jumpStretch = lunge = fallHold = groundNear = 0f;
            kickAge = hitAge = 9f;
            cutPath = null;
        }

        void LateUpdate()
        {
            Pose();
            // The returning glaive flies to a hand that has just been posed, and the trails follow a blade that has.
            if (flying) flying.Tick();
            if (blade) blade.Tick(posedTime);
            if (shiftSweep) shiftSweep.Tick(Time.deltaTime);
        }
        float posedTime; Animator animator; Generics.Dynamics.InverseKinematics solver; bool solveFirst;

        void Pose()
        {
            posedTime = 0f;
            if (beastForm || !hips) { ResetState(); return; }
            var body = model ? model.body : null;
            // Lobby display has no CharacterBody: leave its showcase pose untouched.
            if (companion || !body) return;
            // With the animator stopped (frozen solid, or a falling corpse) nothing rewrites the bones, and every turn would pile up on the last.
            if (!animator) animator = GetComponent<Animator>();
            if (animator && !animator.enabled) return;

            // The bone under the glaive is rewritten by the animator; the glaive's own offset is ours to clear.
            if (glaive) { glaive.transform.localPosition = Vector3.zero; glaive.transform.localRotation = Quaternion.identity; }
            // The rig has a solver of its own that leads hands and feet to their bones. It has to come before this pose, or it takes the left hand off the shaft again.
            if (!solver) solver = GetComponent<Generics.Dynamics.InverseKinematics>();
            if (solver && solver.enabled) { solver.enabled = false; solveFirst = true; }
            if (solver && solveFirst) solver.LateUpdate();
            palmOffset = Vector3.zero;
            if (!knuckle) { knuckle = Build.Child(transform, "finger2.1.r"); offKnuckle = Build.Child(transform, "finger2.1.l"); }

            float dt = Time.deltaTime;
            bool frozen = body.healthComponent && body.healthComponent.isInFrozenState;
            float simDt = frozen || dt <= 0f ? 0f : Mathf.Min(dt, .1f);

            posedTime = simDt;

            UpdateKinematics(body, simDt);
            UpdateRollState(simDt);
            UpdateStanceState(body, simDt);
            UpdateSwingState(simDt);

            float rollBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rollTuck * 1.35f));
            float stanceW = Smooth01(stance);
            float locoW = 1f - rollBlend;

            if (locoW > 1e-4f) ApplyLocomotion(locoW, stanceW);

            float swingW = locoW * (1f - stanceW);
            if (swingW > 1e-4f) ApplySwing(swingW);
            float cutW = CutWeight(simDt) * swingW;
            if (locoW > 1e-4f) ApplyFall((1f - cutW) * swingW);
            if (cutW > 1e-4f) ApplyCut(cutW);

            if (locoW > 1e-4f) ApplyStance(body, locoW);

            if (rolling || rollTuck > 1e-4f) ApplyRoll();
        }

        // ---- Kinematics: multiplayer-safe velocity, acceleration, turn rate, jumps and landings ----

        void UpdateKinematics(CharacterBody body, float dt)
        {
            var motor = body.characterMotor;
            Vector3 bodyPos = body.transform.position;
            float yaw = transform.eulerAngles.y;
            bool grounded = !motor || motor.isGrounded;

            if (!kinInit)
            {
                kinInit = true;
                prevBodyPos = bodyPos;
                prevYaw = yaw;
                wasGrounded = grounded;
                prevVelY = 0f;
                smoothHorizVel = Vector3.zero;
                smoothAccel = Vector3.zero;
                return;
            }
            if (dt <= 0f) return;

            Vector3 vel;
            if (motor && body.hasEffectiveAuthority) vel = motor.velocity;
            else
            {
                Vector3 delta = bodyPos - prevBodyPos;
                // Only a jump of many metres in one frame is a teleport. Fast builds do pass 50 m/s.
                vel = delta.sqrMagnitude < 144f ? delta / dt : Vector3.zero;
            }
            prevBodyPos = bodyPos;

            Vector3 horizVel = new Vector3(vel.x, 0f, vel.z);
            float speed = horizVel.magnitude;
            Vector3 prevSmoothHoriz = smoothHorizVel;
            smoothHorizVel = Vector3.Lerp(smoothHorizVel, horizVel, ExpFactor(14f, dt));
            Vector3 rawAccel = (smoothHorizVel - prevSmoothHoriz) / dt;
            rawAccel = Vector3.ClampMagnitude(rawAccel, 40f);
            smoothAccel = Vector3.Lerp(smoothAccel, rawAccel, ExpFactor(9f, dt));

            float rawYawRate = Mathf.Clamp(Mathf.DeltaAngle(prevYaw, yaw) / dt, -360f, 360f);
            prevYaw = yaw;
            yawRate = Mathf.Lerp(yawRate, rawYawRate, ExpFactor(10f, dt));

            // Detect takeoff, mid-air double jump (Hopoo Feather / jump pad), and landing impact.
            if (grounded)
            {
                if (!wasGrounded && airTime > .08f)
                {
                    landStrength = Mathf.Clamp01(Mathf.Max(.2f, -lastAirVelY / 17f));
                    landTimer = 0f;
                }
                airTime = 0f;
                lastAirVelY = 0f;
            }
            else
            {
                // A jump is counted by the motor on the machine that makes it; others have to tell it from the change in speed. Ramps and blows that lift are not jumps.
                bool owner = motor && body.hasEffectiveAuthority;
                bool launch = owner ? motor.jumpCount > lastJumps || wasGrounded && vel.y > 12f : wasGrounded ? vel.y > 7f : vel.y > 7f && vel.y - airLow > 7f;
                if (launch)
                {
                    bool again = !wasGrounded && airTime > .08f;
                    jumpStretch = Mathf.Clamp01(vel.y / 15f);
                    lastAirVelY = 0f;
                    leadLeg = 1 - leadLeg; kickAge = 0f; kickSize = again ? 1f : .55f;
                    LetGo();
                }
                else if (!wasGrounded && vel.y - prevVelY > 5f) { jumpStretch = Mathf.Max(jumpStretch, .25f); lastAirVelY = 0f; }
                // Seen from another machine a jump arrives over several frames, so it is measured from the slowest moment since the last one.
                airLow = launch || wasGrounded || kickAge < .15f ? vel.y : Mathf.Min(airLow, vel.y);
                airTime += dt;
                if (vel.y < lastAirVelY) lastAirVelY = vel.y;
            }
            if (motor) lastJumps = motor.jumpCount;
            wasGrounded = grounded;
            prevVelY = vel.y;
            if (kickAge < 2f) kickAge += dt;
            lunge = Mathf.MoveTowards(lunge, 0f, dt / .38f);

            bool longFall = !grounded && airTime > .45f && vel.y < -9f;
            fallHold = Mathf.MoveTowards(fallHold, longFall ? 1f : 0f, dt / (longFall ? .35f : .14f));
            bool near = fallHold > .2f && Physics.Raycast(bodyPos, Vector3.down, Mathf.Clamp(-vel.y * .32f, 2f, 22f), LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
            groundNear = Mathf.Lerp(groundNear, near ? 1f : 0f, ExpFactor(13f, dt));

            if (landTimer < 2f) landTimer += dt;
            jumpStretch = Mathf.Lerp(jumpStretch, 0f, ExpFactor(9f, dt));

            bool isIdle = grounded && speed < .4f && !rolling && stance < .05f && swingStep == 0;
            idleTime = isIdle ? idleTime + dt : 0f;

            Vector3 fwd = FlatSafe(transform.forward, Vector3.forward);
            Vector3 rgt = FlatSafe(transform.right, Vector3.right);
            float fwdAccel = Vector3.Dot(smoothAccel, fwd);
            float strafeSpeed = Vector3.Dot(smoothHorizVel, rgt);

            // Turn banking + strafe lean into movement direction.
            float targetRoll = 0f;
            float targetPitch = 0f;
            if (grounded)
            {
                float bank = Mathf.Clamp(-yawRate * speed * .0085f, -14f, 14f);
                float strafe = Mathf.Clamp(-strafeSpeed * .5f, -6f, 6f);
                targetRoll = Mathf.Clamp(bank + strafe, -16f, 16f);
                float sprintDrive = Mathf.InverseLerp(7.5f, 11.5f, speed) * 4f;
                targetPitch = Mathf.Clamp(fwdAccel * .32f + sprintDrive, -8f, 10f);
            }
            else
            {
                targetRoll = Mathf.Clamp(-yawRate * speed * .004f, -8f, 8f);
            }
            leanRoll = Mathf.Lerp(leanRoll, targetRoll, ExpFactor(10f, dt));
            leanPitch = Mathf.Lerp(leanPitch, targetPitch, ExpFactor(10f, dt));

            // Airborne vertical posture: chest lifts on rise, leans forward and tucks knees on fall.
            float wantAirPitch = grounded ? 0f : Mathf.Clamp(-vel.y * .75f, -9f, 11f);
            float wantAirTuck = grounded ? 0f : Mathf.InverseLerp(2f, -12f, vel.y);
            airPitch = Mathf.Lerp(airPitch, wantAirPitch, ExpFactor(8f, dt));
            airTuck = Mathf.Lerp(airTuck, wantAirTuck, ExpFactor(8f, dt));
        }

        /// <summary>A jump during a full-body swing or a change of shape takes the legs back.</summary>
        void LetGo()
        {
            if (cutFromShift) cutReleased = Mathf.Max(cutReleased, .001f);
            var a = model ? model.GetComponent<Animator>() : null; int layer = a ? a.GetLayerIndex("FullBody, Override") : -1;
            if (layer >= 0 && swingStep > 0 && swingStep != 4 && swingFullBody) { a.CrossFadeInFixedTime("BufferEmpty", .1f, layer); swingFullBody = false; }
        }

        void ApplyLocomotion(float weight, float stanceW)
        {
            Vector3 fwd = FlatSafe(transform.forward, Vector3.forward);
            Vector3 rgt = FlatSafe(transform.right, Vector3.right);

            // Landing compression: crisp squat over 0.055s, elastic Dark-Souls recovery over 0.24s.
            float landComp = 0f;
            if (landTimer < .30f && landStrength > 0f)
            {
                float k = landTimer < .055f
                    ? Smooth01(landTimer / .055f)
                    : 1f - Smooth01((landTimer - .055f) / .245f);
                landComp = k * landStrength * weight;
            }

            // Takeoff / double-jump stretch.
            float stretch = jumpStretch * weight;

            // Subtle breathing and poise sway when standing idle.
            float breath = idleTime > 0f ? Mathf.Clamp01(idleTime * 2f) * weight * (1f - stanceW) : 0f;
            float breathSin = Mathf.Sin(Time.time * 2.1f);
            float swaySin = Mathf.Sin(Time.time * 1.15f);

            // Hips vertical offset: landing drop vs takeoff lift (legs compensate below so feet stay grounded).
            float hipY = .07f * stretch - .17f * landComp;
            if (Mathf.Abs(hipY) > 1e-4f) hips.position += Vector3.up * hipY;

            // Attenuate torso leans slightly while aiming so aim remains rock-steady on target.
            float upperScale = weight * (1f - .65f * stanceW);
            float rollDeg = leanRoll * upperScale;
            float pitchDeg = (leanPitch + airPitch) * upperScale + 16f * landComp - 7f * stretch * (1f - stanceW) + 20f * Smooth01(lunge) * weight + 1.2f * breathSin * breath;
            float idleYaw = .9f * swaySin * breath;

            if (Mathf.Abs(rollDeg) > .01f)
            {
                Turn(hips, rollDeg * .32f, fwd);
                Turn(stomach, rollDeg * .34f, fwd);
                Turn(chest, rollDeg * .34f, fwd);
                Turn(neck, -rollDeg * .55f, fwd);
            }
            if (Mathf.Abs(pitchDeg) > .01f)
            {
                Turn(stomach, pitchDeg * .45f, rgt);
                Turn(chest, pitchDeg * .55f, rgt);
                Turn(neck, -pitchDeg * .60f, rgt);
            }
            if (Mathf.Abs(idleYaw) > .01f)
            {
                Turn(stomach, idleYaw * .5f, Vector3.up);
                Turn(chest, idleYaw * .5f, Vector3.up);
                Turn(neck, -idleYaw * .7f, Vector3.up);
            }

            // Geometric knee flexion matching hips drop on landing + light airborne tuck on descent.
            float kick = kickAge < .5f ? Smooth01(kickAge / .09f) * (1f - Smooth01((kickAge - .2f) / .3f)) * kickSize * weight : 0f;
            float held = Smooth01(fallHold) * weight;
            for (int i = 0; i < thighs.Length; i++)
            {
                bool lead = i == leadLeg;
                // The leading knee drives up, the other leg pushes off behind. In a long fall it stays back.
                float thighDeg = -34f * landComp - 14f * airTuck * weight + 8f * stretch * (1f - kick) + kick * (lead ? -58f : 20f) + held * (lead ? -12f : 30f);
                float calfDeg = 68f * landComp + 20f * airTuck * weight - 10f * stretch * (1f - kick) + kick * (lead ? 74f : 16f) + held * (lead ? 10f : 34f);
                Turn(thighs[i], thighDeg, rgt);
                if (i < calves.Length) Turn(calves[i], calfDeg, rgt);
            }

            // The braid comes round after the head does. Where the rig has its own hair physics, that already does it.
            if (hair && hairFree)
            {
                braid = Mathf.Lerp(braid, Mathf.Clamp(-yawRate * .10f, -32f, 32f) + 14f * recoilNow, ExpFactor(6f, Time.deltaTime));
                hair.localRotation = hairRest;
                Turn(hair, braid * weight, Vector3.up); Turn(hair, -22f * stretch + 26f * held, rgt);
            }
        }
        float recoilNow;

        // ---- Dodge Roll: smooth dive-in, shoulder-roll tuck, tidy glaive, and snap-free roll-jump unwind ----

        void UpdateRollState(float dt)
        {
            // Detect a fresh roll starting (including chaining a second Ashen Roll stock).
            if (roll > 0f && (!rolling || roll > prevRollField + .05f))
            {
                rolling = true;
                rollAborting = false;
                rollElapsed = 0f;
                rollDuration = Mathf.Max(rollLength, .12f);
            }
            // Detect abrupt external truncation of roll (e.g., AshenRoll.OnExit setting roll = Min(roll, 0.12) on roll-jump).
            else if (rolling && !rollAborting && prevRollField - roll > dt * 2.5f + .04f)
            {
                rollAborting = true;
                rollAbortElapsed = 0f;
                rollAbortStartAngle = rollAngle;
                rollAbortTargetAngle = rollAngle < 150f ? 0f : 360f;
                rollAbortStartTuck = rollTuck;
            }

            if (dt > 0f && roll > 0f) roll = Mathf.Max(0f, roll - dt);
            prevRollField = roll;

            if (!rolling)
            {
                rollTuck = 0f;
                rollAngle = 0f;
                return;
            }

            if (rollAborting)
            {
                rollAbortElapsed += dt;
                const float AbortTime = .16f;
                float k = Smooth01(rollAbortElapsed / AbortTime);
                rollAngle = Mathf.Lerp(rollAbortStartAngle, rollAbortTargetAngle, k);
                rollTuck = Mathf.Lerp(rollAbortStartTuck, 0f, k);
                if (rollAbortElapsed >= AbortTime)
                {
                    rolling = false;
                    rollAborting = false;
                    rollAngle = 0f;
                    rollTuck = 0f;
                }
                return;
            }

            rollElapsed += dt;
            float u = Mathf.Clamp01(rollElapsed / rollDuration);
            // Front-loaded S-curve: brisk entry dive, clean spin through tuck, smooth uncurl into running stride.
            rollAngle = 360f * Smooth01(Mathf.Pow(u, .90f));
            rollTuck = Mathf.Pow(Mathf.Sin(u * Mathf.PI), .72f);
            if (rollElapsed >= rollDuration)
            {
                rolling = false;
                rollAngle = 0f;
                rollTuck = 0f;
            }
        }

        void ApplyRoll()
        {
            Vector3 right = FlatSafe(transform.right, Vector3.right);
            Vector3 fwd = FlatSafe(transform.forward, Vector3.forward);
            float tuck = rollTuck;
            // Subtle diagonal shoulder-roll cant away from the weapon arm so the knight rolls over the armoured shoulder.
            float cant = -13f * weaponHandSign * tuck;

            hips.position += Vector3.down * (.42f * tuck);
            Turn(hips, rollAngle, right);
            Turn(hips, cant, fwd);
            Turn(stomach, 30f * tuck, right);
            Turn(chest, 32f * tuck, right);
            Turn(neck, 24f * tuck, right);
            for (int i = 0; i < thighs.Length; i++) Turn(thighs[i], -78f * tuck, right);
            for (int i = 0; i < calves.Length; i++) Turn(calves[i], 102f * tuck, right);

            // Tuck both arms and keep the 2.1 m glaive sleekly aligned aft along the body so it never slices the floor.
            if (tuck > .01f && arms[0] != null && arms[0][0] && arms[0][2] && arms[1] != null && arms[1][0] && arms[1][2])
            {
                Quaternion bodyRot = Quaternion.AngleAxis(cant, fwd) * Quaternion.AngleAxis(rollAngle + 45f * tuck, right);
                Vector3 rFwd = bodyRot * fwd;
                Vector3 rUp = bodyRot * Vector3.up;
                Vector3 rRight = bodyRot * right;
                Vector3 side = rRight * weaponHandSign;
                Vector3 chestPos = chest ? chest.position : hips.position + rUp * .22f;

                float armLen = (arms[0][1].position - arms[0][0].position).magnitude + (arms[0][2].position - arms[0][1].position).magnitude;
                if (armLen > .05f)
                {
                    // Weapon arm drawn tight beside the hip/flank; off-hand tucked across the ribs.
                    Vector3 wTarget = chestPos + side * (.34f * armLen) - rUp * (.18f * armLen) - rFwd * (.12f * armLen);
                    Vector3 wPole = side - rFwd * .45f - rUp * .2f;
                    Bend(arms[0], wTarget, wPole, tuck);

                    Vector3 oTarget = chestPos - side * (.12f * armLen) - rUp * (.10f * armLen) + rFwd * (.34f * armLen);
                    Vector3 oPole = -side - rUp * .35f + rFwd * .2f;
                    Bend(arms[1], oTarget, oPole, tuck);

                    if (glaive && !glaiveAway)
                    {
                        Vector3 tidyDir = (-rFwd * .88f + rUp * .36f + side * .28f).normalized;
                        Carry(tidyDir, Smooth01(tuck * 1.4f));
                    }
                }
            }
        }

        // ---- Glaive Swings: heavy torso torque, weight shift and smooth overlap across chained cuts ----

        void UpdateSwingState(float dt)
        {
            float targetHipYaw = 0f, targetTorsoYaw = 0f, targetPitch = 0f, targetDrop = 0f;
            if (swingStep > 0)
            {
                swingElapsed += dt;
                hitAge += dt;
                if (swingElapsed >= swingDuration * 1.25f) { swingStep = 0; cutPath = null; }
                else if (swingElapsed < swingDuration)
                {
                    float t = Mathf.Clamp01(swingElapsed / swingDuration);
                    bool heavy = swingStep >= 3;
                    // Cut 1 & 3 sweep right-to-left (+coil -> -strike); Cut 2 returns left-to-right (-coil -> +strike).
                    float dir = swingStep == 2 ? -1f : swingStep == 4 ? .25f : 1f;
                    float amp = swingFullBody ? .78f : 1f;

                    float windEnd = heavy ? .22f : .19f;
                    float strikeEnd = heavy ? .48f : .45f;

                    // Hips lead the torso slightly for natural proximal-to-distal overlap.
                    float th = Mathf.Clamp01(t + .03f);
                    float hipWave = SwingWave(th, windEnd, strikeEnd, heavy ? 11f : 8f, heavy ? -15f : -11f) * dir;
                    float torsoWave = SwingWave(t, windEnd, strikeEnd, heavy ? 22f : 15f, heavy ? -28f : -20f) * dir;
                    float pitchWave = SwingWave(t, windEnd, strikeEnd, heavy ? -14f : -6f, swingStep == 4 ? 26f : heavy ? 18f : 10f);
                    float impactBump = t > windEnd && t < strikeEnd + .16f
                        ? Mathf.Sin(Mathf.Clamp01((t - windEnd) / (strikeEnd + .16f - windEnd)) * Mathf.PI)
                        : 0f;

                    targetHipYaw = swingFullBody ? hipWave * amp : 0f;
                    targetTorsoYaw = torsoWave * amp;
                    targetPitch = pitchWave * amp;
                    targetDrop = (swingStep == 4 ? .32f : heavy ? .16f : .07f) * impactBump * (swingFullBody ? 1f : .55f);
                }
            }

            if (dt > 0f)
            {
                // Quick swings need a quicker body, or the twist arrives after the blow.
                float k = ExpFactor(24f * Mathf.Max(1f, .5f / Mathf.Max(swingDuration, .05f)), dt);
                curSwingHipYaw = Mathf.Lerp(curSwingHipYaw, targetHipYaw, k);
                curSwingTorsoYaw = Mathf.Lerp(curSwingTorsoYaw, targetTorsoYaw, k);
                curSwingPitch = Mathf.Lerp(curSwingPitch, targetPitch, k);
                curSwingDrop = Mathf.Lerp(curSwingDrop, targetDrop, k);
            }
        }

        static float SwingWave(float t, float windEnd, float strikeEnd, float windVal, float strikeVal)
        {
            if (t < windEnd) return windVal * Smooth01(t / windEnd);
            if (t < strikeEnd) return Mathf.Lerp(windVal, strikeVal, Smooth01((t - windEnd) / (strikeEnd - windEnd)));
            return Mathf.Lerp(strikeVal, 0f, Smooth01((t - strikeEnd) / (1f - strikeEnd)));
        }

        void ApplySwing(float weight)
        {
            float hipYaw = curSwingHipYaw * weight;
            float torsoYaw = curSwingTorsoYaw * weight;
            float pitch = curSwingPitch * weight;
            float drop = curSwingDrop * weight;

            if (Mathf.Abs(hipYaw) + Mathf.Abs(torsoYaw) + Mathf.Abs(pitch) + Mathf.Abs(drop) < .01f) return;

            Vector3 rgt = FlatSafe(transform.right, Vector3.right);
            if (drop > 1e-4f) hips.position += Vector3.down * drop;
            if (Mathf.Abs(hipYaw) > .01f) Turn(hips, hipYaw, Vector3.up);
            if (Mathf.Abs(torsoYaw) > .01f)
            {
                Turn(stomach, torsoYaw * .44f, Vector3.up);
                Turn(chest, torsoYaw * .56f, Vector3.up);
                Turn(neck, -(hipYaw + torsoYaw) * .65f, Vector3.up);
            }
            if (Mathf.Abs(pitch) > .01f)
            {
                Turn(stomach, pitch * .42f, rgt);
                Turn(chest, pitch * .58f, rgt);
                Turn(neck, -pitch * .65f, rgt);
            }
        }

        float CutWeight(float dt)
        {
            if (swingStep == 0 || cutPath == null) return 0f;
            if (cutReleased > 0f) cutReleased += dt;
            float t = swingElapsed / swingDuration, hold = swingStep == 3 ? .86f : .70f;
            return (1f - Smooth01((t - hold) / (1.25f - hold))) * (1f - Smooth01(cutReleased / .12f));
        }

        /// <summary>Both hands take the glaive along the path of the strike.</summary>
        void ApplyCut(float w)
        {
            if (!glaive || !chest || arms[0] == null || arms[1] == null || !arms[0][0] || !arms[0][2] || !arms[1][0] || !arms[1][2]) return;
            armSpan = (arms[0][1].position - arms[0][0].position).magnitude + (arms[0][2].position - arms[0][1].position).magnitude;
            if (armSpan < .05f) return;
            float check = Mathf.Min(.06f, .14f * swingDuration), t = swingElapsed / swingDuration;
            // Meeting a body holds the blade back for a moment before it is pulled through.
            if (hitAge < check * 2f) t -= .05f * Mathf.Sin(hitAge / (check * 2f) * Mathf.PI);
            Cuts.Sample(cutPath, t, out var hand, out var along);
            var f = Facing(); Vector3 right = f * Vector3.right, fwd = f * Vector3.forward, dir = f * along;

            // The rig twists the shoulders for a one-handed cut. Square them to the grip so that both hands can hold on.
            Vector3 line = f * Vector3.Scale(Quaternion.Inverse(f) * (arms[0][0].position - arms[1][0].position), new Vector3(1f, 0f, 1f));
            if (stomach && line.sqrMagnitude > 1e-4f)
            {
                float now = Vector3.SignedAngle(right, line, Vector3.up), want = Mathf.Clamp(Mathf.Atan2(hand.x, Mathf.Max(hand.z, .2f)) * Mathf.Rad2Deg * .5f - 8f, -38f, 30f);
                float turn = Mathf.Clamp(want - now, -95f, 95f) * .85f * w;
                Turn(stomach, turn * .4f, Vector3.up); Turn(chest, turn * .6f, Vector3.up); Turn(neck, -turn, Vector3.up);
            }
            Bend(arms[0], chest.position + f * (hand * armSpan), right * .7f - Vector3.up * .6f - fwd * .2f, w);
            Grip(-dir, w);
            Carry(dir, w, Vector3.Cross(f * cutNormal, dir));

            var g = glaive.transform; Vector3 shaft = g.position - g.up * .08f;
            float far = Vector3.Distance(shaft, arms[1][0].position) / armSpan, near = w * (1f - Smooth01((far - 1.05f) / .35f));
            if (near < .01f || !offKnuckle) return;
            Vector3 pole = -right * .7f - Vector3.up * .6f - fwd * .1f;
            Bend(arms[1], shaft, pole, near);
            Grip(-g.up, near, 1);
            var held = arms[1][2].rotation;
            Bend(arms[1], shaft - (offKnuckle.position - arms[1][2].position) * .8f, pole, near);
            arms[1][2].rotation = held;
        }

        /// <summary>Falling a long way the blade trails up behind the shoulder, and the point comes down to meet the ground.</summary>
        void ApplyFall(float weight)
        {
            float w = Smooth01(fallHold) * weight;
            if (w < .01f || !glaive || !chest || arms[0] == null || !arms[0][0] || !arms[0][2]) return;
            var f = Facing(); float n = Smooth01(groundNear);
            Vector3 hand = Vector3.Lerp(new Vector3(.62f, -.05f, -.12f), new Vector3(.50f, .02f, .40f), n), along = Vector3.Slerp(new Vector3(.38f, .62f, -.68f), new Vector3(.22f, -.78f, .58f), n).normalized;
            Bend(arms[0], chest.position + f * (hand * armSpan), f * new Vector3(.8f, -.3f, -.5f), w);
            Grip(f * -along, w);
            Carry(f * along, w, f * Vector3.forward);
        }

        // ---- Javelin Stance: draw, breathing sway, whip release, follow-through, catch reach & recoil ----

        void UpdateStanceState(CharacterBody body, float dt)
        {
            bool on = body.inputBank && Time.time < aimUntil && !rolling;
            if (!on && stance > 0f) lowering = true;
            else if (on) lowering = false;

            if (dt > 0f)
            {
                stance = Mathf.MoveTowards(stance, on ? 1f : 0f, dt / (on ? .15f : .22f));
                aimHoldTime = on && !glaiveAway ? aimHoldTime + dt : 0f;

                // Detect the exact frame the thrown glaive lands back in the hand for catch recoil.
                if (wasGlaiveAway && !glaiveAway)
                {
                    catchRecoilTimer = 0f;
                    catchDir = body.inputBank && body.inputBank.aimDirection.sqrMagnitude > 1e-4f
                        ? body.inputBank.aimDirection.normalized
                        : FlatSafe(transform.forward, Vector3.forward);
                }
                wasGlaiveAway = glaiveAway;
                if (catchRecoilTimer < 2f) catchRecoilTimer += dt;

                // Smoothly draw back from the outstretched catch pose into the next javelin draw after a catch.
                bool holdOut = glaiveAway || Time.time - releasedAt < .38f;
                catchReturn = holdOut ? 1f : Mathf.MoveTowards(catchReturn, 0f, dt / .20f);

                // Anticipatory reach when the returning glaive nears the knight's hand (even after lowering aim).
                bool incoming = glaiveAway && flying && flying.ReturnProgress > .52f;
                float wantCatch = incoming && !rolling ? Mathf.InverseLerp(.52f, .92f, flying.ReturnProgress) : 0f;
                catchReach = Mathf.Lerp(catchReach, wantCatch, ExpFactor(14f, dt));
            }
        }

        void ApplyStance(CharacterBody body, float locoW)
        {
            if (!body.inputBank || arms[0] == null || arms[1] == null || !arms[0][0] || !arms[0][2] || !arms[1][0] || !arms[1][2]) return;

            float w = Smooth01(stance) * locoW;
            // Catch recoil envelope: sharp impact jolt in 0.035s, springy settle out over 0.22s.
            float recoil = 0f;
            if (catchRecoilTimer < .26f)
            {
                recoil = catchRecoilTimer < .035f
                    ? Smooth01(catchRecoilTimer / .035f)
                    : 1f - Smooth01((catchRecoilTimer - .035f) / .225f);
                recoil *= locoW;
            }
            recoilNow = recoil;
            float looseCatchW = (1f - w) * Mathf.Clamp01(catchReach * .95f + recoil * .8f) * locoW;
            if (w <= 1e-4f && looseCatchW <= 1e-4f && recoil <= 1e-4f) return;

            Vector3 aim = body.inputBank.aimDirection;
            if (aim.sqrMagnitude < 1e-6f) aim = FlatSafe(transform.forward, Vector3.forward);
            else aim.Normalize();

            SafeBasis(aim, transform.right, out Vector3 right, out Vector3 up);
            float hand = weaponHandSign;
            Vector3 throwSide = right * hand;

            // Elevation pitch so looking straight up/down engages the spine naturally instead of locking upright.
            float aimPitchDeg = Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
            float spineElev = Mathf.Clamp(-aimPitchDeg * .36f, -24f, 22f);

            // Staggered proximal-to-distal kinematic whip after Release() (projectile fires at t = 0.06s).
            float sinceRel = Time.time - releasedAt;
            bool inRelease = glaiveAway || sinceRel < .38f;

            float hipDrive, chestDrive, armDrive, offDrive, followDrop, lungePitch;
            if (!inRelease)
            {
                // Smoothly return from outstretched catch stance back into the drawn javelin coil (no 1-frame snap on catch).
                float ret = Smooth01(catchReturn);
                hipDrive = ret;
                chestDrive = ret * .90f;
                armDrive = ret;
                offDrive = ret;
                followDrop = 0f;
                lungePitch = 0f;
            }
            else if (sinceRel < .38f)
            {
                // 1. Hips fire FIRST (0.00 -> 0.065s)
                hipDrive = Smooth01(sinceRel / .065f);
                // 2. Stomach & chest whip right behind (0.015 -> 0.095s) with slight overshoot settling back
                float cFwd = Smooth01((sinceRel - .015f) / .08f);
                float cSettle = Smooth01((sinceRel - .14f) / .22f);
                chestDrive = cFwd * 1.15f - .25f * cSettle;
                // 3. Off-hand snaps back in athletic counter-pull (0.01 -> 0.085s)
                offDrive = Smooth01((sinceRel - .01f) / .075f);
                // 4. Throwing arm micro-cocks (0..0.02s) then whips explosively through t = 0.06s to full extension at 0.105s
                float cock = sinceRel < .025f ? -0.10f * Mathf.Sin(sinceRel / .025f * Mathf.PI) : 0f;
                armDrive = cock + Smooth01((sinceRel - .022f) / .083f);
                // 5. Follow-through dip (0.10 -> 0.20s) relaxing back into ready catch height (0.20 -> 0.36s)
                followDrop = sinceRel < .10f ? 0f : Mathf.Sin(Mathf.Clamp01((sinceRel - .10f) / .26f) * Mathf.PI);
                lungePitch = Mathf.Sin(Mathf.Clamp01(sinceRel / .22f) * Mathf.PI) * 17f;
            }
            else
            {
                // Glaive is still flying: hold poised open-hand catch stance.
                hipDrive = 1f;
                chestDrive = .90f;
                armDrive = 1f;
                offDrive = 1f;
                followDrop = 0f;
                lungePitch = 0f;
            }

            // Subtle breathing sway during poised hold (fades out during release whip).
            float holdAmp = (1f - Mathf.Clamp01(armDrive)) * w;
            float swayA = Mathf.Sin(aimHoldTime * 2.3f) * holdAmp;
            float swayB = Mathf.Cos(aimHoldTime * 1.45f) * holdAmp;

            // Torso coil -> whip -> catch recoil.
            float hipTwist = Mathf.Lerp(15f, -16f, hipDrive) * hand * w;
            float chestTwist = (Mathf.Lerp(38f, -29f, chestDrive) * hand + 23f * hand * recoil) * w + 18f * hand * recoil * (1f - w);
            float totalPitch = (spineElev + lungePitch + 1.3f * swayA) * w - 7f * recoil;

            if (Mathf.Abs(hipTwist) > .01f) Turn(hips, hipTwist, Vector3.up);
            if (Mathf.Abs(chestTwist) > .01f)
            {
                Turn(stomach, chestTwist * .42f, Vector3.up);
                Turn(chest, chestTwist * .58f, Vector3.up);
                Turn(neck, -(hipTwist + chestTwist) * .88f, Vector3.up);
            }
            if (Mathf.Abs(totalPitch) > .01f)
            {
                Turn(stomach, totalPitch * .42f, right);
                Turn(chest, totalPitch * .58f, right);
                Turn(neck, -totalPitch * .55f, right);
            }
            if (clavicles[0] && w > .01f)
            {
                // Lift throwing shoulder slightly on draw (+angle * hand around aim), relax/drop through follow-through.
                float clavLift = Mathf.Lerp(10f, -6f, Mathf.Clamp01(armDrive)) * hand * w;
                Turn(clavicles[0], clavLift, aim);
            }

            float armLen = (arms[0][1].position - arms[0][0].position).magnitude + (arms[0][2].position - arms[0][1].position).magnitude;
            if (armLen < .05f) return;

            if (w > 1e-4f)
            {
                // Throwing hand target: drawn back behind ear -> whips forward past release -> dips on follow-through -> reaches to catch.
                Vector3 back = throwSide * .34f + up * (.42f + .022f * swayA) - aim * (.44f - .015f * swayB);
                Vector3 releaseFront = aim * .90f + up * .08f - throwSide * .14f;
                Vector3 catchReady = aim * .74f + up * (.10f + .018f * swayA) + throwSide * .08f;

                Vector3 throwDir;
                if (armDrive <= 1f)
                    throwDir = Vector3.LerpUnclamped(back, releaseFront, armDrive);
                else
                    throwDir = releaseFront;

                if (inRelease && sinceRel > .10f)
                {
                    float toCatch = Smooth01((sinceRel - .10f) / .24f);
                    throwDir = Vector3.Lerp(releaseFront, catchReady, toCatch) - up * (.20f * followDrop) - throwSide * (.12f * followDrop);
                }
                else if (!inRelease && catchReturn > 1e-4f)
                {
                    // Return cleanly from catchReady -> back after catching the glaive.
                    throwDir = Vector3.Lerp(back, catchReady, Smooth01(catchReturn));
                }

                // Follow the returning glaive with the open hand. Close in, the glaive follows the hand instead.
                if (glaiveAway && flying && catchReach > .01f)
                {
                    Vector3 toGlaive = flying.transform.position - arms[0][0].position;
                    float far = Mathf.Clamp01((toGlaive.magnitude - 1.5f) / 4f);
                    Vector3 gDir = toGlaive.normalized;
                    if (far > 0f && Vector3.Dot(gDir, aim) > .15f)
                        throwDir = Vector3.Lerp(throwDir, gDir * .82f + up * .06f, catchReach * .55f * far);
                }

                // Heavy glaive catch recoil jolt back toward shoulder.
                if (recoil > .001f)
                    throwDir += (-aim * .36f - up * .10f + throwSide * .12f) * recoil;

                Vector3 throwPole = Vector3.Lerp(throwSide - up * .28f - aim * .38f, throwSide * .65f - up * .55f - aim * .2f, Mathf.Clamp01(armDrive));
                Bend(arms[0], arms[0][0].position + throwDir * armLen, throwPole, w);

                // Off-hand points cleanly at target during draw, whips back past hip as counterbalance on release, and flows smoothly back on catch.
                Vector3 offPoint = aim * .82f + up * (.09f - .015f * swayA) - throwSide * .08f;
                Vector3 offPull = -throwSide * .36f - up * .48f - aim * .30f;
                Vector3 offSettle = -throwSide * .28f - up * .66f + aim * .08f;
                Vector3 offTarget;
                if (!inRelease)
                    offTarget = Vector3.Lerp(offPoint, offSettle, Smooth01(catchReturn));
                else if (offDrive < 1f)
                    offTarget = Vector3.Lerp(offPoint, offPull, offDrive);
                else
                    offTarget = Vector3.Lerp(offPull, offSettle, Smooth01((sinceRel - .12f) / .24f));
                Bend(arms[1], arms[1][0].position + offTarget * armLen, -up - throwSide * .35f, w);

                // While it is away the real glaive stays hidden in the waiting hand: that is the place the flying one comes home to.
                catchBlade = (aim * .6f + up * .55f).normalized;
                if (glaive && glaiveAway)
                {
                    Grip(catchBlade, w * Mathf.Lerp(.15f, 1f, flying ? flying.Closing : 1f));
                    Carry(catchBlade, 1f);
                }

                // Align glaive shaft cleanly along aim; relax wrist slightly faster when lowering so the blade tips gracefully down first.
                if (glaive && !glaiveAway)
                {
                    float wristW = lowering ? Smooth01(Mathf.InverseLerp(.20f, .88f, stance)) * locoW : w;
                    // Drawn, the point rides high so the blade shows over the shoulder from behind; the throw levels it.
                    float high = .34f * (1f - Mathf.Clamp01(armDrive)) + .18f * recoil;
                    Vector3 bladeAim = inRelease ? (aim + up * high).normalized : Vector3.Slerp((aim + up * high).normalized, catchBlade, Smooth01(catchReturn));
                    Grip(bladeAim, wristW);
                    Carry(bladeAim, wristW);
                }
            }
            else if (looseCatchW > 1e-4f)
            {
                // Player lowered aim while glaive was away: still raise weapon arm to catch it and absorb catch recoil.
                Vector3 cDir = catchDir = Vector3.Slerp(FlatSafe(transform.forward, Vector3.forward), aim, .5f).normalized;
                if (glaiveAway && flying)
                {
                    Vector3 toG = flying.transform.position - arms[0][0].position;
                    float far = Mathf.Clamp01((toG.magnitude - 1.5f) / 4f);
                    if (Vector3.Dot(toG, cDir) > 0f) cDir = Vector3.Slerp(cDir, toG.normalized, far * .6f);
                }
                Vector3 handTarget = cDir * .74f + up * .10f + throwSide * .12f + (-cDir * .36f - up * .10f + throwSide * .10f) * recoil;
                Bend(arms[0], arms[0][0].position + handTarget * armLen, throwSide * .6f - up * .6f, looseCatchW);
                catchBlade = (cDir * .6f + Vector3.up * .55f).normalized;
                if (glaive)
                {
                    Grip(catchBlade, looseCatchW * (glaiveAway && flying ? Mathf.Lerp(.15f, 1f, flying.Closing) : 1f));
                    Carry(catchBlade, glaiveAway ? 1f : looseCatchW);
                }
            }
        }

        // ---- Quaternion & IK Math Helpers (singularity-free, NaN-free) ----

        static float ExpFactor(float lambda, float dt) => 1f - Mathf.Exp(-lambda * dt);
        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        static Vector3 FlatSafe(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : fallback;
        }

        static void Turn(Transform b, float degrees, Vector3 axis)
        {
            if (!b || axis.sqrMagnitude < 1e-8f || Mathf.Abs(degrees) < 1e-4f) return;
            b.rotation = Quaternion.AngleAxis(degrees, axis) * b.rotation;
        }

        internal static Quaternion SafeFromTo(Vector3 from, Vector3 to)
        {
            float fm = from.sqrMagnitude, tm = to.sqrMagnitude;
            if (fm < 1e-8f || tm < 1e-8f) return Quaternion.identity;
            Vector3 a = from / Mathf.Sqrt(fm), b = to / Mathf.Sqrt(tm);
            float dot = Vector3.Dot(a, b);
            if (dot > .999999f) return Quaternion.identity;
            if (dot < -.9999f)
            {
                Vector3 perp = Vector3.Cross(a, Vector3.right);
                if (perp.sqrMagnitude < 1e-4f) perp = Vector3.Cross(a, Vector3.up);
                return Quaternion.AngleAxis(180f, perp.normalized);
            }
            return Quaternion.FromToRotation(a, b);
        }

        /// <summary>Builds a continuous, singularity-free right/up basis for any aim direction, including straight up or straight down.</summary>
        internal static void SafeBasis(Vector3 aim, Vector3 fallbackRight, out Vector3 right, out Vector3 up)
        {
            if (aim.sqrMagnitude < 1e-8f) aim = Vector3.forward;
            else aim.Normalize();

            Vector3 crossRight = Vector3.Cross(Vector3.up, aim);
            float sinPole = crossRight.magnitude;

            Vector3 flatRight = Vector3.ProjectOnPlane(fallbackRight, aim);
            if (flatRight.sqrMagnitude < 1e-6f) flatRight = Vector3.ProjectOnPlane(Vector3.right, aim);
            if (flatRight.sqrMagnitude < 1e-6f) flatRight = Vector3.ProjectOnPlane(Vector3.forward, aim);
            flatRight.Normalize();
            if (sinPole > 1e-4f && Vector3.Dot(flatRight, crossRight) < 0f) flatRight = -flatRight;

            float poleBlend = Smooth01(Mathf.InverseLerp(.05f, .25f, sinPole));
            Vector3 levelRight = sinPole > 1e-4f ? crossRight / sinPole : flatRight;
            right = Vector3.ProjectOnPlane(Vector3.Slerp(flatRight, levelRight, poleBlend), aim);
            if (right.sqrMagnitude < 1e-6f) right = flatRight;
            right.Normalize();
            up = Vector3.Cross(aim, right);
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
        }

        /// <summary>Bends a two-bone arm so that the hand reaches a point, with the elbow towards the given side.</summary>
        static void Bend(Transform[] arm, Vector3 target, Vector3 pole, float w)
        {
            if (arm == null || arm.Length < 3 || !arm[0] || !arm[1] || !arm[2] || w <= 1e-4f) return;
            Quaternion upper = arm[0].rotation, lower = arm[1].rotation;
            Vector3 root = arm[0].position, mid = arm[1].position, end = arm[2].position;
            float a = (mid - root).magnitude, b = (end - mid).magnitude;
            if (a < 1e-4f || b < 1e-4f) return;

            float minLen = Mathf.Abs(a - b) + .01f, maxLen = (a + b) * .995f;
            if (maxLen <= minLen) return;

            Vector3 to = target - root;
            float toMag = to.magnitude;
            Vector3 dir = toMag > 1e-5f ? to / toMag : (end - root).sqrMagnitude > 1e-6f ? (end - root).normalized : Vector3.down;
            float c = Mathf.Clamp(toMag, minLen, maxLen);

            Vector3 side = Vector3.ProjectOnPlane(pole, dir);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.ProjectOnPlane(mid - root, dir);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(dir, Mathf.Abs(dir.y) < .9f ? Vector3.up : Vector3.right);
            side.Normalize();

            float cos = Mathf.Clamp((a * a + c * c - b * b) / (2f * a * c), -1f, 1f);
            float sin = Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));
            Vector3 elbow = root + dir * (a * cos) + side * (a * sin);

            arm[0].rotation = SafeFromTo(arm[1].position - root, elbow - root) * arm[0].rotation;
            arm[1].rotation = SafeFromTo(arm[2].position - arm[1].position, root + dir * c - arm[1].position) * arm[1].rotation;
            Quaternion upperTo = arm[0].rotation, lowerTo = arm[1].rotation;
            arm[0].rotation = Quaternion.Slerp(upper, upperTo, w);
            arm[1].rotation = Quaternion.Slerp(lower, lowerTo, w);
        }
    }

    /// <summary>The thrown glaive: flies out to where it struck, then comes back on the clock of the catch bar. It passes through the open palm at the middle of the window. Every machine draws its own.</summary>
    public class FlyingGlaive : MonoBehaviour
    {
        const float Out = .16f, Hang = .22f, Home = FormController.WindowCentre, SnapTime = .05f, Arrival = .4f;
        Vector3 to, outDir, from, snapFrom;
        Quaternion outRot, snapRot;
        float start, total, snapAt = -1f;
        public AshmaneLook look;
        /// <summary>The player pressed too early or too late: the glaive goes wide and takes the long way round.</summary>
        internal bool missed;

        float Age => Time.time - start;
        /// <summary>0 as it leaves the target, 1 when it is at the hand.</summary>
        internal float ReturnProgress => Mathf.Clamp01((Age - Hang) / (Home - Hang));
        /// <summary>How far the fingers have closed around it.</summary>
        internal float Closing => snapAt >= 0f ? 1f : Mathf.Clamp01((ReturnProgress - .86f) / .14f) * (1f - Mathf.Clamp01((Age - Home) / .08f)) + Mathf.Clamp01((Age - total + .08f) / .08f);

        public static FlyingGlaive Throw(AshmaneLook look, Vector3 from, Vector3 to, float total, int element)
        {
            var g = new GameObject("AshmaneGlaive");
            var f = g.AddComponent<FlyingGlaive>();
            f.from = from; f.to = to; f.total = total; f.look = look; f.start = Time.time;
            Vector3 delta = to - from;
            f.outDir = delta.sqrMagnitude > 1e-6f ? delta.normalized : Vector3.forward;
            f.outRot = Util.QuaternionSafeLookRotation(f.outDir);
            look.flying = f;

            var m = new GameObject("Mesh");
            m.transform.SetParent(g.transform, false);
            m.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            m.AddComponent<MeshFilter>().sharedMesh = look.glaive.GetComponent<MeshFilter>().sharedMesh;
            m.AddComponent<MeshRenderer>().sharedMaterial = look.glaive.sharedMaterial;
            Vfx.Flame(g.transform, element, .5f, 30f, .3f);
            Vfx.Trail(g.transform, element, .5f, .22f);
            g.transform.SetPositionAndRotation(from, f.outRot);
            return f;
        }

        /// <summary>Caught: the last of the way is covered at once, from wherever it is.</summary>
        public void Snap() { if (snapAt >= 0f) return; snapAt = Time.time; snapFrom = transform.position; snapRot = transform.rotation; }

        /// <summary>Hands over to the glaive the knight is holding, in the same place.</summary>
        public void Arrive()
        {
            if (look) { if (look.flying == this) look.flying = null; look.glaiveAway = false; look.Show(); look = null; }
            Destroy(gameObject);
        }

        /// <summary>Called after the knight has been posed.</summary>
        internal void Tick()
        {
            if (!look || !look.glaive) { Destroy(gameObject); return; }
            var hand = look.Palm; Vector3 home = hand.position;
            // The mesh stands along its own up axis; this object points forward.
            Quaternion held = hand.rotation * Quaternion.Euler(-90f, 0f, 0f);
            float age = Age;

            if (snapAt >= 0f)
            {
                float s = Mathf.Clamp01((Time.time - snapAt) / SnapTime), e = s * s;
                transform.SetPositionAndRotation(Vector3.Lerp(snapFrom, home, e), Quaternion.Slerp(snapRot, held, e));
                if (s >= 1f) Arrive();
                return;
            }
            if (age >= total) { Arrive(); return; }
            if (age < Out)
            {
                float u = age / Out;
                transform.position = Vector3.Lerp(from, to, 1f - (1f - u) * (1f - u));
                transform.rotation = outRot * Quaternion.AngleAxis(age * 720f, Vector3.forward);
                return;
            }
            if (age < Hang)
            {
                // It shivers in the strike before it turns round.
                float hu = (age - Out) / (Hang - Out);
                transform.position = to;
                transform.rotation = outRot * Quaternion.Euler(Mathf.Sin(hu * Mathf.PI * 5f) * (1f - hu) * 4f, 0f, age * 720f);
                return;
            }

            Vector3 way = home - to, side = Vector3.Cross(way, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(way, Vector3.right);
            side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.right;
            Vector3 arc = (side * 3.5f + Vector3.up * 2f) * Mathf.Clamp01(way.magnitude / 20f);
            Quaternion spin = Quaternion.AngleAxis(age * 1400f, Vector3.up) * Quaternion.Euler(75f, 0f, 0f);

            if (age < Home)
            {
                // Most of the way home as the perfect window opens, and still moving when it reaches the palm.
                float u = (age - Hang) / (Home - Hang), k = u * u * (3f - 2f * u) + Arrival * u * u * (u - 1f);
                transform.position = to + way * k + arc * Mathf.Sin(k * Mathf.PI);
                transform.rotation = Quaternion.Slerp(Quaternion.Slerp(outRot, spin, (age - Hang) / .14f), held, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.66f, .94f, u)));
                return;
            }

            // Nobody closed a hand on it: it runs on past the shoulder with the speed it had, comes round and settles.
            float l = (age - Home) / (total - Home);
            Vector3 speed = Vector3.ClampMagnitude((way - arc * Mathf.PI) * (Arrival / (Home - Hang)), 20f) * (missed ? 1.45f : 1f);
            // Round the outside of the throwing arm, not through the body.
            if (Vector3.Dot(side, look.transform.right) < 0f) side = -side;
            float bulge = Mathf.Sin(Mathf.Pow(l, 1.4f) * Mathf.PI); bulge *= bulge;
            transform.position = home + speed * ((total - Home) * l * (1f - l) * (1f - l)) + side * (bulge * (missed ? 2.2f : 1.4f)) + Vector3.up * (bulge * .3f);
            float turning = Mathf.SmoothStep(0f, 1f, l / .2f) * (1f - Mathf.SmoothStep(0f, 1f, (l - .72f) / .28f));
            transform.rotation = Quaternion.Slerp(held, spin, turning);
        }

        void OnDestroy()
        {
            if (!look) return;
            if (look.flying == this) look.flying = null;
            look.glaiveAway = false;
            look.Show();
        }
    }
}
