using System.Collections.Generic;
using System.IO;
using System.Text;
using RoR2;
using UnityEngine;

namespace Ashmane
{
    /// <summary>The beast's skeleton and baked clips, read once from beast.anim.</summary>
    internal class BeastData
    {
        public class Clip { public string name; public float fps; public bool loop; public int frames; public Vector3[] pos; public Quaternion[] rot; public float Length => frames / fps; }

        public string[] names; public int[] parents; public Vector3[] restPos; public Quaternion[] restRot;
        public readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        static BeastData loaded;
        public static BeastData Get => loaded ?? (loaded = Read(Assets.Bytes("beast.anim")));

        static BeastData Read(byte[] bytes)
        {
            var d = new BeastData();
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(5)) != "AANM1") throw new InvalidDataException("beast.anim");
                r.ReadByte();
                string Name() => Encoding.ASCII.GetString(r.ReadBytes(r.ReadUInt16()));
                Vector3 V() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                Quaternion Q() => new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int nb = r.ReadInt32();
                d.names = new string[nb]; d.parents = new int[nb]; d.restPos = new Vector3[nb]; d.restRot = new Quaternion[nb];
                for (int i = 0; i < nb; i++) { d.names[i] = Name(); d.parents[i] = r.ReadInt32(); d.restPos[i] = V(); d.restRot[i] = Q(); }
                int nc = r.ReadInt32();
                for (int c = 0; c < nc; c++)
                {
                    var k = new Clip { name = Name(), fps = r.ReadSingle(), loop = r.ReadByte() != 0, frames = r.ReadInt32() };
                    k.pos = new Vector3[k.frames * nb]; k.rot = new Quaternion[k.frames * nb];
                    for (int i = 0; i < k.pos.Length; i++) { k.pos[i] = V(); k.rot[i] = Q(); }
                    d.clips[k.name] = k;
                }
            }
            return d;
        }
    }

    /// <summary>Plays the beast's baked clips: speed-matched locomotion underneath, attacks layered on top, head aimed at what you look at.</summary>
    public class BeastAnimator : MonoBehaviour
    {
        public Transform[] bones;
        public SkinnedMeshRenderer skin;
        [System.NonSerialized] public CharacterBody body;
        [System.NonSerialized] public bool airborne;

        const float WalkStride = 1.19f, RunStride = 3.82f, SprintStride = 4.87f, StretchStride = 6.4f, BoundStride = 8.6f, SideStride = 4.4f, BackStride = 3.6f, SprintSpeed = 12.18f;
        const float PushTime = .10f, PouncePushTime = .12f;
        const float BiteOpenPose = .27f, BiteClosedPose = .45f, KickTime = .44f;

        BeastData data;
        BeastData.Clip idle, sit, walk, run, sprint, stretch, bound, sideLeft, sideRight, back, jump, kickLeft, kickRight, fall, land, pounce, slam, spring, vault, shift, swipeLeft, swipeRight, bite, devour, roar;
        Vector3[] pos, airPos, actionOffset, outgoingOffset, groundPos;
        Quaternion[] rot, airRot, actionTwist, outgoingTwist, groundRot;
        float[] locomotionInfluence;
        int[] legSide, aimBones, maneBones;
        Leg[] legs;
        int hips, spine, chest, tailBase, tailTip;

        float phase, idleTime, stillFor, gaitSpeed, moveWeight, sitWeight, runWeight, sprintWeight;
        float launchAge = 1f, airWeight, fallPose, jumpPose, riseWeight, pouncePose, pounceWeight, pounceAge;
        float landAge = 1f, impact, landingStrength, verticalSpeed, airLow, lastYaw;
        bool visible, wasAir, wasPouncing;
        Vector3 previousPosition, previousVelocity, remoteVelocity;
        Vector2 headAim;
        Quaternion ground = Quaternion.identity;
        Spring chestMotion, tailMotion, maneMotion;
        // Travel in the body's own frame: how much of it is sideways or backwards, and how far the hips turn towards it.
        float sideWeight, backWeight, pelvisYaw, stretchWeight, boundWeight, skim, airTime, kickWeight;
        int lastJumps; bool jumped, kickSide, kicking;
        Vector3 travel;
        Sweep claws; JawSnap teeth;

        BeastData.Clip action;
        float actionStart, actionTime, actionLength, actionBlend = 1f, actionBlendTime;
        bool actionFull;

        struct Leg
        {
            public int upper, lower, ankle, paw;
            public float bindHeight, release, outgoingRelease;
        }

        struct Spring
        {
            public Vector3 value;
            Vector3 velocity;

            // Analytical damped spring, evaluated against the current target for this frame.
            public void Step(Vector3 target, float frequency, float dt)
            {
                float damping = .75f * frequency, oscillation = .661438f * frequency;
                float fade = Mathf.Exp(-damping * dt);
                float sin = Mathf.Sin(oscillation * dt), cos = Mathf.Cos(oscillation * dt);
                Vector3 offset = value - target;
                Vector3 wave = (velocity + damping * offset) / oscillation;
                value = target + fade * (offset * cos + wave * sin);
                velocity = fade * (velocity * cos - (oscillation * offset + damping * wave) * sin);
            }
        }

        public static BeastAnimator Create(Transform model)
        {
            var d = BeastData.Get;
            var root = new GameObject("AshmaneBeast") { layer = model.gameObject.layer };
            root.SetActive(false);
            root.transform.SetParent(model, false);
            var a = root.AddComponent<BeastAnimator>();
            a.bones = new Transform[d.names.Length];
            for (int i = 0; i < d.names.Length; i++)
            {
                var b = new GameObject(d.names[i]).transform;
                b.SetParent(d.parents[i] < 0 ? root.transform : a.bones[d.parents[i]], false);
                b.localPosition = d.restPos[i]; b.localRotation = d.restRot[i];
                a.bones[i] = b;
            }
            var g = new GameObject("BeastMesh") { layer = model.gameObject.layer };
            g.transform.SetParent(root.transform, false);
            var s = a.skin = g.AddComponent<SkinnedMeshRenderer>();
            s.bones = a.bones; s.rootBone = a.bones[0];
            s.sharedMesh = Assets.Mesh("beast.lmsh", a.bones);
            s.localBounds = new Bounds(new Vector3(0f, 1f, 0f), Vector3.one * 6f);
            s.updateWhenOffscreen = false;
            root.SetActive(true);
            return a;
        }

        public Transform Bone(string name)
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i].name == name) return bones[i];
            return transform;
        }

        void Awake()
        {
            data = BeastData.Get;
            int n = bones.Length;
            pos = new Vector3[n];
            rot = new Quaternion[n];
            airPos = new Vector3[n];
            airRot = new Quaternion[n];
            groundPos = new Vector3[n];
            groundRot = new Quaternion[n];
            actionOffset = new Vector3[n];
            actionTwist = new Quaternion[n];
            outgoingOffset = new Vector3[n];
            outgoingTwist = new Quaternion[n];
            locomotionInfluence = new float[n];
            legSide = new int[n];

            idle = data.clips["idle"];
            sit = data.clips["sit"];
            walk = data.clips["walk"];
            run = data.clips["run"];
            sprint = data.clips["sprint"];
            jump = data.clips["jump"];
            fall = data.clips["fall"];
            stretch = data.clips["stretch"]; bound = data.clips["bound"];
            sideLeft = data.clips["side_l"]; sideRight = data.clips["side_r"]; back = data.clips["back"];
            kickLeft = data.clips["airkick_l"]; kickRight = data.clips["airkick_r"];
            spring = data.clips["spring"]; vault = data.clips["vault"]; shift = data.clips["shift"]; devour = data.clips["devour"];
            land = data.clips["land"];
            pounce = data.clips["pounce"];
            slam = data.clips["slam"];
            swipeLeft = data.clips["swipe_l"];
            swipeRight = data.clips["swipe_r"];
            bite = data.clips["bite"];
            roar = data.clips["roar"];

            int Index(string name) => System.Array.IndexOf(data.names, name);
            hips = Index("hips");
            spine = Index("spine1");
            chest = Index("chest");
            tailBase = Index("tail1");
            tailTip = Index("tail4");
            aimBones = new[] { Index("neck1"), Index("neck2"), Index("head") };
            var mane = new List<int>();
            for (int i = 0; i < n; i++)
            {
                string name = data.names[i];
                if (name.StartsWith("mane_")) mane.Add(i);
                legSide[i] = name.EndsWith("_fl") ? -1 : name.EndsWith("_fr") ? 1 : 0;
                bool rear = name.EndsWith("_hl") || name.EndsWith("_hr") || name.StartsWith("tail");
                locomotionInfluence[i] = rear || name == "root" ? 1f : name == "hips" ? .85f :
                    i == spine ? .55f : name == "spine2" ? .30f : i == chest ? .18f : 0f;
            }
            maneBones = mane.ToArray();
            legs = new[]
            {
                new Leg { upper = Index("arm_fl"), lower = Index("fore_fl"), ankle = Index("wrist_fl"), paw = Index("paw_fl") },
                new Leg { upper = Index("arm_fr"), lower = Index("fore_fr"), ankle = Index("wrist_fr"), paw = Index("paw_fr") },
                new Leg { upper = Index("thigh_hl"), lower = Index("shin_hl"), ankle = Index("hock_hl"), paw = Index("paw_hl") },
                new Leg { upper = Index("thigh_hr"), lower = Index("shin_hr"), ankle = Index("hock_hr"), paw = Index("paw_hr") }
            };
            for (int i = 0; i < legs.Length; i++)
                for (int b = legs[i].paw; b >= 0; b = data.parents[b])
                    legs[i].bindHeight += data.restPos[b].y;
            ClearActionBlend();
        }

        /// <summary>Plays a skill clip once over the given time.</summary>
        public void Play(string clip, float seconds, bool fullBody = false)
        {
            if (data == null || !data.clips.TryGetValue(clip, out var next)) return;
            action = next;
            actionStart = Time.time;
            actionTime = 0f;
            actionLength = Mathf.Max(seconds, .001f);
            actionFull = fullBody;
            if (teeth) { teeth.Fade(); teeth = null; }
            if (claws) claws.Stop();
            bool contact = next == slam || next == spring || next == vault;
            BeginActionBlend(next == shift ? .001f : Mathf.Clamp(actionLength * .14f, .014f, contact ? .032f : .055f));
            stillFor = 0f;
        }

        /// <summary>How long the jaw takes to shut. The burning teeth use the same figure.</summary>
        public static float CloseTime(float length) => Mathf.Min(.09f, .22f * length);

        /// <summary>The luminous jaws of the current bite. They let go as soon as the next strike starts.</summary>
        float spinStart=-10f;
        internal void Spin() => spinStart=Time.time;

        public void Bare(JawSnap jaws) => teeth = jaws;

        /// <summary>Devour has something between its teeth: shake it.</summary>
        public void Wrench()
        {
            if (action != bite) return;
            action = devour;
            BeginActionBlend(.04f);
        }

        /// <summary>Four burning lines that taper out of the air and end at the paw.</summary>
        public void Claws(int side, float length, float pitch, int element)
        {
            if (!claws) claws = Sweep.Create(transform, "AshmaneClawTrail");
            Transform paw = bones[side < 0 ? legs[0].paw : legs[1].paw];
            Quaternion tilt = Quaternion.AngleAxis(Mathf.Clamp(pitch, -50f, 50f) * .6f, Vector3.right);
            Vector3 centre = new Vector3(0f, 1f, .3f), a = new Vector3(side * 2.1f, 1.55f, .6f), b = new Vector3(side * 1.95f, 1.05f, 3.15f), c = new Vector3(-side * .8f, -.5f, 1.75f);
            Vector3 At(float u) => centre + tilt * (a * ((1f - u) * (1f - u)) + b * (2f * u * (1f - u)) + c * (u * u));
            const float From = .13f, To = .36f;
            claws.Strike((int lane, float t, float lead, out Vector3 inner, out Vector3 outer) =>
            {
                float u = Mathf.InverseLerp(From, To, t), head = Mathf.InverseLerp(From, To, lead), near = head > .01f ? u / head : 1f;
                Vector3 tip = transform.InverseTransformPoint(paw.position + paw.forward * .18f);
                Vector3 p = At(u) + (tip - At(head)) * (near * near * near);
                Vector3 across = new Vector3(side * .45f, .9f, 0f), spread = across * ((lane - 1.5f) * Mathf.Lerp(.36f, .12f, near * near));
                float width = .24f * Mathf.Sin(Mathf.Clamp01(near * .92f + .04f) * Mathf.PI) * (lane == 0 || lane == 3 ? .7f : 1f);
                inner = transform.TransformPoint(p + spread - across * width); outer = transform.TransformPoint(p + spread + across * width);
            }, 4, element, length, From, To, .79f, 2.65f);
        }

        /// <summary>How a pounce ended, told to every machine.</summary>
        public void EndPounce(States.PounceEnd.Ending ending, float fallSpeed)
        {
            airborne = false; wasPouncing = false; pounceWeight = 0f;
            impact = Mathf.Max(impact, fallSpeed);
            if (ending == States.PounceEnd.Ending.Spring) { Play("spring", .40f); jumped = kicking = false; return; }
            if (ending == States.PounceEnd.Ending.Leap) { Play("vault", .28f); jumped = kicking = false; return; }
            const float Length = .36f;
            Play("slam", Length);
            skim = 1f;
            // The hind legs leave the ground at 58% of the clip, which is a little over a quarter into the gallop.
            phase = Mathf.Repeat(.28f - .58f * Length * Cadence(gaitSpeed), 1f);
            landAge = 1f;
        }

        public void Stop()
        {
            if (action == null) return;
            action = null;
            BeginActionBlend(.075f);
        }

        void ClearActionBlend()
        {
            for (int i = 0; i < bones.Length; i++)
            {
                actionOffset[i] = outgoingOffset[i] = Vector3.zero;
                actionTwist[i] = outgoingTwist[i] = Quaternion.identity;
            }
            for (int i = 0; i < legs.Length; i++) legs[i].release = legs[i].outgoingRelease = 0f;
            actionBlend = 1f;
        }

        void BeginActionBlend(float length)
        {
            System.Array.Copy(actionOffset, outgoingOffset, bones.Length);
            System.Array.Copy(actionTwist, outgoingTwist, bones.Length);
            for (int i = 0; i < legs.Length; i++) legs[i].outgoingRelease = legs[i].release;
            actionBlend = 0f;
            actionBlendTime = length;
        }

        static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static float Response(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);

        void FramePair(BeastData.Clip clip, float t, out int a, out int b, out float between)
        {
            float frame = clip.loop ? Mathf.Repeat(t, 1f) * clip.frames : Mathf.Clamp01(t) * (clip.frames - 1);
            int first = (int)frame;
            between = frame - first;
            a = first % clip.frames * bones.Length;
            b = (clip.loop ? (first + 1) % clip.frames : Mathf.Min(first + 1, clip.frames - 1)) * bones.Length;
        }

        void BlendClip(BeastData.Clip clip, float t, float weight, Vector3[] positions, Quaternion[] rotations)
        {
            if (weight <= 0f) return;
            FramePair(clip, t, out int a, out int b, out float between);
            for (int i = 0; i < bones.Length; i++)
            {
                Vector3 p = Vector3.LerpUnclamped(clip.pos[a + i], clip.pos[b + i], between);
                Quaternion q = Quaternion.SlerpUnclamped(clip.rot[a + i], clip.rot[b + i], between);
                positions[i] = Vector3.LerpUnclamped(positions[i], p, weight);
                rotations[i] = weight >= 1f ? q : Quaternion.SlerpUnclamped(rotations[i], q, weight);
            }
        }

        void LateUpdate()
        {
            if (data == null || !skin) return;
            if (skin.forceRenderingOff)
            {
                if (visible)
                {
                    visible = wasAir = wasPouncing = jumped = kicking = false;
                    sideWeight = backWeight = pelvisYaw = stretchWeight = boundWeight = skim = airTime = kickWeight = 0f;
                    if (claws) claws.Stop();
                    if (teeth) teeth.Fade();
                    teeth = null;
                    moveWeight = sitWeight = airWeight = pounceWeight = riseWeight = stillFor = gaitSpeed = 0f;
                    launchAge = landAge = 1f;
                    impact = landingStrength = 0f;
                    action = null;
                    ClearActionBlend();
                    chestMotion = tailMotion = maneMotion = default;
                    ground = Quaternion.identity;
                    headAim = Vector2.zero;
                }
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f || body && body.healthComponent && body.healthComponent.isInFrozenState) return;
            var motor = body ? body.characterMotor : null;
            Vector3 velocity = ReadVelocity(motor, dt);
            bool owner = motor && motor.hasEffectiveAuthority;
            // The paws follow the ground that is really covered, and that includes the lunge of an attack.
            float travelSpeed = new Vector2(travel.x, travel.z).magnitude;
            bool off = airborne || motor && !motor.isGrounded;
            airTime = off ? airTime + dt : 0f;
            bool leap = Launched(motor, owner, off, velocity.y);
            if (leap && action == shift && actionTime > .08f) Stop();
            // A bump in the ground at speed is not a jump: the gallop runs on over it.
            bool air = off && (airborne || jumped || airTime > .13f || velocity.y < -6f && airTime > .07f);
            if (!off) jumped = false;
            UpdateAir(air, leap, velocity.y, dt);
            UpdateGait(travelSpeed, air, dt);
            SampleGround();
            if (airWeight > 0f) SampleAir();

            TurnHips();
            ApplyLean(motor, velocity, travelSpeed, air, dt);
            bool support = !air && moveWeight > .6f;
            if (support) CaptureGroundPose();
            ApplyAction(dt);
            ApplyFollowThrough();

            skim = Mathf.MoveTowards(skim, 0f, dt / .7f);
            if (!air) pos[hips].y -= .11f * Ease(skim) * moveWeight;
            if (landAge < land.Length && !air)
                pos[hips].y -= .12f * landingStrength * moveWeight * Mathf.Sin(Mathf.PI * Ease(landAge / land.Length));

            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localPosition = pos[i];
                bones[i].localRotation = rot[i];
            }
            float spin = Mathf.Clamp01((Time.time-spinStart)/.36f);
            if (spin < 1f)
                transform.localRotation *= Quaternion.Euler(0,360*Mathf.SmoothStep(0,1,spin),-16*Mathf.Sin(spin*Mathf.PI));
            else if (support) SupportPaws();
            Look(dt);
            if (claws) claws.Tick(dt);
        }

        /// <summary>A real jump, as opposed to a ramp or a blow that lifts. The motor counts jumps on the machine that makes them.</summary>
        bool Launched(CharacterMotor motor, bool owner, bool off, float vertical)
        {
            int count = motor ? motor.jumpCount : 0;
            bool launch = off && !airborne && (owner ? count > lastJumps || !wasAir && airTime < .05f && vertical > 12f : wasAir ? vertical > 6f && vertical - airLow > 7f : vertical > 7f && !jumped);
            lastJumps = count;
            // Seen from another machine a jump arrives over several frames, so it is measured from the slowest moment since the last one.
            airLow = launch || !off || launchAge < .15f ? vertical : Mathf.Min(airLow, vertical);
            if (!launch) return false;
            kicking = wasAir && action != spring && action != vault;
            if (kicking) kickSide = !kickSide;
            jumped = true;
            return true;
        }

        /// <summary>Hips and hind legs turn towards the way of travel. Chest and head stay with the prey.</summary>
        void TurnHips()
        {
            float yaw = pelvisYaw * Ease(moveWeight) * (1f - Ease(airWeight));
            if (Mathf.Abs(yaw) < .1f) return;
            rot[hips] = Quaternion.AngleAxis(yaw, Vector3.up) * rot[hips];
            rot[spine] = Quaternion.AngleAxis(-yaw * .25f, Vector3.up) * rot[spine];
            rot[chest] = Quaternion.AngleAxis(-yaw * .35f, Vector3.up) * rot[chest];
            rot[aimBones[0]] = Quaternion.AngleAxis(-yaw * .4f, Vector3.up) * rot[aimBones[0]];
        }

        Vector3 ReadVelocity(CharacterMotor motor, float dt)
        {
            if (!motor)
            {
                visible = true;
                return Vector3.zero;
            }

            Vector3 position = motor.transform.position;
            if (!visible)
            {
                previousPosition = position;
                previousVelocity = motor.velocity;
                remoteVelocity = travel = motor.velocity;
                lastJumps = motor.jumpCount;
                verticalSpeed = motor.velocity.y;
                lastYaw = transform.parent.eulerAngles.y;
                visible = true;
            }
            Vector3 displacement = position - previousPosition;
            previousPosition = position;
            if (displacement.sqrMagnitude < 144f) travel = Vector3.Lerp(travel, displacement / dt, Response(26f, dt));
            if (motor.hasEffectiveAuthority) return motor.velocity;

            // Remote bodies are moved by network snapshots, so use the interpolated position.
            const float TeleportDistance = 12f;
            if (displacement.sqrMagnitude > TeleportDistance * TeleportDistance)
                remoteVelocity = Vector3.zero;
            else
                remoteVelocity = Vector3.Lerp(remoteVelocity, displacement / dt, Response(20f, dt));
            return remoteVelocity;
        }

        void UpdateAir(bool air, bool launch, float vertical, float dt)
        {
            if (air)
            {
                // Coming off an edge there is nothing to push against.
                if (launch) launchAge = 0f;
                else if (!wasAir) launchAge = PushTime;
                else launchAge += dt;

                if (vertical > 2f) impact = 0f;
                else impact = Mathf.Max(impact, -vertical);
                landAge = 1f;

                float push = Mathf.Clamp01(launchAge / PushTime);
                float desiredJump = push < 1f ? Mathf.Lerp(.12f, .56f, push) :
                    Mathf.Lerp(.56f, 1f, Mathf.InverseLerp(12f, 0f, vertical));
                float desiredRise = push < 1f ? 1f : 1f - Ease(Mathf.InverseLerp(1.5f, -2.5f, vertical));
                float desiredFall = Ease(Mathf.InverseLerp(0f, -14f, vertical));
                float response = wasAir ? Response(36f, dt) : 1f;
                jumpPose = Mathf.Lerp(jumpPose, desiredJump, response);
                riseWeight = Mathf.Lerp(riseWeight, desiredRise, response);
                fallPose = Mathf.Lerp(fallPose, desiredFall, response);

                if (airborne && !wasPouncing)
                    pounceAge = vertical < -2f ? PouncePushTime + .08f : 0f;
                if (airborne)
                {
                    pounceAge += dt;
                    float flightPose = Mathf.Lerp(.33f, 1f, Mathf.InverseLerp(8f, -17f, vertical));
                    pouncePose = pounceAge < PouncePushTime ? Mathf.Lerp(0f, .33f, Ease(pounceAge / PouncePushTime)) :
                        Mathf.Lerp(.33f, flightPose, Ease((pounceAge - PouncePushTime) / .08f));
                }
            }
            else if (wasAir)
            {
                landAge = 0f;
                kicking = false;
                landingStrength = Mathf.InverseLerp(1.5f, 14f, impact) * (wasPouncing || action == slam ? .38f : 1f);
                if (landingStrength > .12f && action != slam) phase = gaitSpeed > 4f ? .45f : .27f;
                impact = 0f;
            }
            else landAge += dt;

            airWeight = Mathf.MoveTowards(airWeight, air ? 1f : 0f, dt / (air ? .065f : .090f));
            pounceWeight = Mathf.MoveTowards(pounceWeight, airborne ? 1f : 0f, dt / .065f);
            kickWeight = kicking && air ? 1f - Ease((launchAge - .32f) / .14f) : Mathf.MoveTowards(kickWeight, 0f, dt / .08f);
            wasPouncing = airborne;
            wasAir = air;
            verticalSpeed = vertical;
        }

        void UpdateGait(float travelSpeed, bool air, float dt)
        {
            gaitSpeed = Mathf.Lerp(gaitSpeed, travelSpeed, Response(25f, dt));
            runWeight = Ease(Mathf.InverseLerp(2.5f, 5f, gaitSpeed));
            sprintWeight = Ease(Mathf.InverseLerp(8.8f, 12.2f, gaitSpeed));
            float stride = Mathf.Lerp(Mathf.Lerp(WalkStride, RunStride, runWeight), SprintStride, sprintWeight);
            // Past a sprint the cat covers more ground with each bound, and only a little of the speed goes into quicker legs.
            float reach = gaitSpeed > SprintSpeed ? gaitSpeed / Cadence(gaitSpeed) : stride;
            if (skim > 0f && gaitSpeed > SprintSpeed) reach *= 1f + .12f * skim;
            stretchWeight = Mathf.InverseLerp(SprintStride, StretchStride, reach);
            boundWeight = Mathf.InverseLerp(StretchStride, BoundStride, reach);
            UpdateDirection(travelSpeed, dt);
            float across = Mathf.Abs(sideWeight);
            reach = Mathf.Lerp(Mathf.Lerp(reach, Mathf.Min(Mathf.Max(BackStride, gaitSpeed / 5f), 5f), backWeight), Mathf.Min(Mathf.Max(SideStride, gaitSpeed / 5f), 6f), across);
            if (gaitSpeed < 3f) reach = Mathf.Min(reach, Mathf.Lerp(WalkStride, 3f, gaitSpeed / 3f));
            if (!air)
            {
                phase = Mathf.Repeat(phase + dt * gaitSpeed / reach, 1f);
                moveWeight = Mathf.MoveTowards(moveWeight, Ease(Mathf.InverseLerp(.15f, 1.15f, travelSpeed)), dt / (travelSpeed > gaitSpeed ? .075f : .16f));
            }
            stillFor = air || travelSpeed > .2f || action != null ? 0f : stillFor + dt;
            bool seated = !body || stillFor > 7f;
            sitWeight = Mathf.MoveTowards(sitWeight, seated ? 1f : 0f, dt / (seated ? .55f : .23f));
            idleTime += dt;
        }

        /// <summary>Gallop cycles per second. It levels off a little above four.</summary>
        static float Cadence(float speed) => speed <= SprintSpeed ? speed / SprintStride : 2.5f + 1.9f * (1f - Mathf.Exp((SprintSpeed - speed) / 11f));

        void UpdateDirection(float speed, float dt)
        {
            float wantSide = 0f, wantBack = 0f, wantYaw = 0f;
            if (speed > 1.5f)
            {
                Vector3 local = transform.parent.InverseTransformDirection(travel);
                float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, off = Mathf.Abs(angle), fold = off > 90f ? 180f - off : off;
                float drive = Mathf.InverseLerp(1.5f, 4f, speed);
                wantSide = Ease(Mathf.InverseLerp(42f, 78f, fold)) * Mathf.Sign(angle) * drive;
                wantBack = Ease(Mathf.InverseLerp(82f, 98f, off)) * drive;
                wantYaw = Mathf.Clamp((90f - off) / 8f, -1f, 1f) * Mathf.Sign(angle) * Mathf.Min(fold, 45f) * (1f - Mathf.Abs(wantSide) * .75f) * drive;
            }
            float k = Response(16f, dt);
            sideWeight = Mathf.Lerp(sideWeight, wantSide, k);
            backWeight = Mathf.Lerp(backWeight, wantBack, k);
            pelvisYaw = Mathf.Lerp(pelvisYaw, wantYaw, k);
        }

        void SampleGround()
        {
            BlendClip(idle, idleTime / idle.Length, 1f, pos, rot);
            BlendClip(sit, idleTime / sit.Length, Ease(sitWeight), pos, rot);
            if (moveWeight > 0f)
            {
                BlendClip(runWeight >= 1f ? run : walk, phase, 1f, airPos, airRot);
                if (runWeight < 1f) BlendClip(run, phase, runWeight, airPos, airRot);
                BlendClip(sprint, phase, sprintWeight, airPos, airRot);
                BlendClip(stretch, phase, stretchWeight, airPos, airRot);
                BlendClip(bound, phase, boundWeight, airPos, airRot);
                BlendClip(back, phase, backWeight, airPos, airRot);
                BlendClip(sideWeight > 0f ? sideRight : sideLeft, phase, Mathf.Abs(sideWeight), airPos, airRot);
                BlendPose(airPos, airRot, Ease(moveWeight));
            }

            float t = landAge / land.Length;
            if (t < 1f)
            {
                float weight = landingStrength * (1f - Ease(moveWeight)) * Ease(t / .17f) * (1f - Ease(Mathf.InverseLerp(.50f, 1f, t)));
                BlendClip(land, t, weight, pos, rot);
            }
        }

        void SampleAir()
        {
            BlendClip(fall, fallPose, 1f, airPos, airRot);
            BlendClip(jump, jumpPose, riseWeight, airPos, airRot);
            BlendClip(kickSide ? kickLeft : kickRight, launchAge / KickTime, kickWeight, airPos, airRot);
            // Falling a long way, the tail keeps the balance.
            float drop = Ease(Mathf.InverseLerp(.55f, 1.2f, airTime)) * fallPose * (1f - kickWeight) * (1f - pounceWeight);
            if (drop > 0f)
            {
                airRot[tailBase] = Quaternion.Euler(7f * drop * Mathf.Sin(airTime * 2.3f), 15f * drop * Mathf.Sin(airTime * 3.4f), 0f) * airRot[tailBase];
                airRot[tailTip] = Quaternion.Euler(0f, 17f * drop * Mathf.Sin(airTime * 3.4f - .9f), 0f) * airRot[tailTip];
                airRot[hips] = Quaternion.Euler(0f, 0f, -3.5f * drop * Mathf.Sin(airTime * 3.4f)) * airRot[hips];
            }
            BlendClip(pounce, pouncePose, Ease(pounceWeight), airPos, airRot);
            BlendPose(airPos, airRot, Ease(airWeight));
        }

        void BlendPose(Vector3[] positions, Quaternion[] rotations, float weight)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                pos[i] = Vector3.LerpUnclamped(pos[i], positions[i], weight);
                rot[i] = Quaternion.SlerpUnclamped(rot[i], rotations[i], weight);
            }
        }

        /// <summary>Clips that start with all four legs and then hand them back to the gait.</summary>
        bool Whole(BeastData.Clip clip) => clip == slam || clip == spring || clip == vault || clip == shift;

        float SkillWeight(int bone, int swipeSide, bool maul, float weight, float followLocomotion)
        {
            float preserve = locomotionInfluence[bone];
            if (!Whole(action) && legSide[bone] != 0)
            {
                if (swipeSide != 0) preserve = legSide[bone] == swipeSide ? 0f : 1f;
                else preserve = maul && !actionFull ? .58f : .92f;
            }
            return weight * (1f - followLocomotion * preserve);
        }

        void ApplyAction(float dt)
        {
            if (action == null && actionBlend >= 1f) return;

            float weight = 0f, followLocomotion = 0f;
            int a = 0, b = 0, swipeSide = 0;
            float between = 0f;
            bool maul = action == bite || action == devour;
            if (action != null)
            {
                swipeSide = action == swipeLeft ? -1 : action == swipeRight ? 1 : 0;
                bool combo = swipeSide != 0 || maul && !actionFull;
                actionTime += Mathf.Min(dt, Mathf.Max(0f, Time.time - actionStart));
                float openAt = actionLength * (actionFull ? .30f : .24f / 1.05f);
                float closeAt = openAt + CloseTime(actionLength), end = actionLength;
                float t = Mathf.Clamp01(actionTime / end);
                // The state can queue the next Rend just as the current swing ends.
                float recover = combo ? 1f - Ease((actionTime - end - .028f) / .095f) :
                    1f - Ease(Mathf.InverseLerp(Whole(action) ? .58f : .73f, 1f, t));
                weight = combo ? recover * Mathf.Lerp(1f, .70f, Ease(Mathf.InverseLerp(.58f, 1f, t))) : recover;
                followLocomotion = Mathf.Max(moveWeight, airWeight);
                if (action == slam) followLocomotion *= Ease(Mathf.InverseLerp(.36f, .70f, t));
                else if (action == spring || action == vault) followLocomotion *= Ease(Mathf.InverseLerp(.45f, .85f, t));
                else if (action == shift) followLocomotion *= Ease(Mathf.InverseLerp(.10f, .42f, t));
                else if (actionFull)
                    followLocomotion = maul ? Mathf.Max(airWeight, moveWeight * Ease(Mathf.InverseLerp(.28f, .66f, t))) : 0f;
                if (maul)
                {
                    // Keep the jaw and the effect together even as attack speed changes.
                    if (actionTime <= openAt) t = Mathf.Lerp(0f, BiteOpenPose, actionTime / openAt);
                    else if (actionTime < closeAt) t = Mathf.Lerp(BiteOpenPose, BiteClosedPose, Mathf.InverseLerp(openAt, closeAt, actionTime));
                    else t = Mathf.Lerp(BiteClosedPose, 1f, Mathf.InverseLerp(closeAt, end, actionTime));
                }
                FramePair(action, t, out a, out b, out between);
            }

            if (actionBlend < 1f) actionBlend = Mathf.Min(1f, actionBlend + dt / actionBlendTime);
            float blend = Ease(actionBlend);
            for (int i = 0; i < bones.Length; i++)
            {
                Vector3 offset = Vector3.zero;
                Quaternion twist = Quaternion.identity;
                float w = weight > 0f ? SkillWeight(i, swipeSide, maul, weight, followLocomotion) : 0f;
                if (w > 0f)
                {
                    Vector3 p = Vector3.LerpUnclamped(action.pos[a + i], action.pos[b + i], between);
                    Quaternion q = Quaternion.SlerpUnclamped(action.rot[a + i], action.rot[b + i], between);
                    offset = (p - pos[i]) * w;
                    twist = Quaternion.SlerpUnclamped(Quaternion.identity, Quaternion.Inverse(rot[i]) * q, w);
                }
                actionOffset[i] = Vector3.LerpUnclamped(outgoingOffset[i], offset, blend);
                actionTwist[i] = Quaternion.SlerpUnclamped(outgoingTwist[i], twist, blend);
                pos[i] += actionOffset[i];
                rot[i] *= actionTwist[i];
            }
            for (int i = 0; i < legs.Length; i++)
            {
                bool free = actionFull && !maul || Whole(action) || maul && !actionFull && i < 2 ||
                    swipeSide == legSide[legs[i].paw] && swipeSide != 0;
                legs[i].release = Mathf.Lerp(legs[i].outgoingRelease, free ? weight : 0f, blend);
            }
            if (weight <= 0f && actionTime > 0f) action = null;
        }

        void ApplyLean(CharacterMotor motor, Vector3 velocity, float travelSpeed, bool air, float dt)
        {
            Transform parent = transform.parent;
            float yaw = parent.eulerAngles.y;
            float yawRate = Mathf.Clamp(Mathf.DeltaAngle(lastYaw, yaw) / dt, -270f, 270f);
            lastYaw = yaw;
            Vector3 localTravel = parent.InverseTransformDirection(velocity);
            float acceleration = parent.InverseTransformDirection(velocity - previousVelocity).z / dt;
            previousVelocity = velocity;

            float side = Mathf.Clamp(-yawRate * travelSpeed * .006f + localTravel.x * .55f, -11f, 11f);
            // In a pounce the whole body banks into the turn.
            if (airborne) side = Mathf.Clamp(-yawRate * .17f, -26f, 26f);
            float pitch = air ? 0f : Mathf.Clamp(acceleration * .10f, -7f, 6f);
            float twist = Mathf.Clamp(yawRate * Mathf.InverseLerp(0f, 8f, travelSpeed) * .04f, -8f, 8f);
            chestMotion.Step(new Vector3(pitch, twist, side), 18f, dt);
            tailMotion.Step(-chestMotion.value, 10f, dt);
            maneMotion.Step(chestMotion.value + tailMotion.value * .35f, 13f, dt);

            Quaternion target = Quaternion.identity;
            if (motor && !air)
            {
                Vector3 up = parent.InverseTransformDirection(motor.estimatedGroundNormal);
                if (up.y > .4f) target = Quaternion.FromToRotation(Vector3.up, up);
            }
            else if (pounceWeight > 0f)
            {
                float trajectory = Mathf.Atan2(-velocity.y, Mathf.Max(travelSpeed, 4f)) * Mathf.Rad2Deg;
                target = Quaternion.Euler(Mathf.Clamp(trajectory * .4f, -10f, 16f) * Ease(pounceWeight), 0f, 0f);
            }
            ground = Quaternion.Slerp(ground, target, Response(13f, dt));
            transform.localRotation = ground * Quaternion.Euler(0f, 0f, chestMotion.value.z * Mathf.Lerp(.42f, .85f, pounceWeight));
            turnLead = Mathf.Lerp(turnLead, airborne ? Mathf.Clamp(yawRate * .16f, -24f, 24f) : 0f, Response(14f, dt));
        }

        float turnLead;

        void ApplyFollowThrough()
        {
            Vector3 chestLag = chestMotion.value;
            rot[spine] = Quaternion.Euler(chestLag * .30f) * rot[spine];
            rot[chest] = Quaternion.Euler(chestLag * .28f) * rot[chest];
            rot[tailBase] = Quaternion.Euler(tailMotion.value * .62f) * rot[tailBase];
            rot[tailTip] = Quaternion.Euler(tailMotion.value * .28f) * rot[tailTip];
            for (int i = 0; i < maneBones.Length; i++)
            {
                int index = maneBones[i];
                rot[index] = Quaternion.Euler(maneMotion.value * .30f) * rot[index];
            }
        }

        void CaptureGroundPose()
        {
            for (int i = 0; i < bones.Length; i++)
            {
                int parent = data.parents[i];
                groundRot[i] = parent < 0 ? rot[i] : groundRot[parent] * rot[i];
                groundPos[i] = parent < 0 ? pos[i] : groundPos[parent] + groundRot[parent] * pos[i];
            }
        }

        void SupportPaws()
        {
            // Preserve the sampled gait under torso motion and let the attacking limb leave it.
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                float height = groundPos[leg.paw].y - leg.bindHeight;
                float weight = (1f - Ease(Mathf.InverseLerp(.01f, .12f, height))) * (1f - legs[i].release) *
                    Ease(Mathf.InverseLerp(.60f, .95f, moveWeight)) * (1f - Ease(airWeight));
                if (weight <= 0f) continue;

                Transform upper = bones[leg.upper], lower = bones[leg.lower], ankle = bones[leg.ankle];
                Vector3 root = upper.position, first = lower.position - root, second = ankle.position - lower.position;
                Quaternion ankleRotation = Quaternion.Slerp(ankle.rotation, transform.rotation * groundRot[leg.ankle], weight);
                Vector3 goal = Vector3.Lerp(ankle.position, transform.TransformPoint(groundPos[leg.ankle]), weight) - root;
                float lenA = first.magnitude, lenB = second.magnitude;
                Vector3 direction = goal.normalized;
                Vector3 pole = Vector3.ProjectOnPlane(first, direction).normalized;
                if (direction.sqrMagnitude < .5f || pole.sqrMagnitude < .5f) continue;
                float distance = Mathf.Clamp(goal.magnitude, Mathf.Abs(lenA - lenB) + .001f, (lenA + lenB) * .999f);
                float along = (lenA * lenA - lenB * lenB + distance * distance) / (2f * distance);
                Vector3 elbow = direction * along + pole * Mathf.Sqrt(Mathf.Max(0f, lenA * lenA - along * along));
                upper.rotation = Quaternion.FromToRotation(first, elbow) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(ankle.position - lower.position, root + direction * distance - lower.position) * lower.rotation;
                ankle.rotation = ankleRotation;
                Transform paw = bones[leg.paw];
                paw.rotation = Quaternion.Slerp(paw.rotation, transform.rotation * groundRot[leg.paw], weight);
            }
        }

        void Look(float dt)
        {
            Vector2 target = Vector2.zero;
            if (body && body.inputBank)
            {
                Vector3 aim = transform.InverseTransformDirection(body.inputBank.aimDirection);
                float yaw = Mathf.Clamp(Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, -65f, 65f);
                float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg, -35f, 35f);
                yaw *= Ease(Mathf.InverseLerp(-.95f, -.25f, aim.z));
                float weight = action == roar || action == shift || action == devour ? 0f : (1f - Ease(sitWeight)) * Mathf.Lerp(action != null ? .14f : .32f, .10f, pounceWeight);
                target = new Vector2(yaw, pitch) * weight;
                target.x += turnLead;
            }
            headAim = Vector2.Lerp(headAim, target, Response(22f, dt));
            Quaternion offset = Quaternion.AngleAxis(headAim.x, transform.up) * Quaternion.AngleAxis(headAim.y, transform.right);
            for (int i = 0; i < aimBones.Length; i++) bones[aimBones[i]].rotation = offset * bones[aimBones[i]].rotation;
        }
    }
}
