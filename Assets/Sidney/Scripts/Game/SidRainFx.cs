using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Update 2.0 rain volume: one place that sets up the "Rain" particle system, used by the
    /// scene builder (SidneyGameBuilder.MakeRain) and again at runtime (SidWeather), so an old scene and a
    /// rebuilt one rain the same way.
    /// The old emitter was a Box (40, 1, 40) turned by Euler(90, 0, 0): a 40 m tall, 1 m thick wall of
    /// drops running through the camera (bands, curtains, giant bars, drops born and dying mid-air).
    /// Now: an unrotated flat box high above the camera that SidWeather keeps ahead of it, drops that fall
    /// by Velocity over Lifetime, fade in/out over their life and near the lens (Sidney/Rain), die on
    /// roofs and streets (World collision) and leave a small ring splash there.</summary>
    public static class SidRainFx
    {
        public const string SplashName = "Splash";
        public const float Height = 12f;             // birth plane above the anchor (SidWeather keeps it >= 15 m above the ground, >= 3 m above the lens)
        public const float Lifetime = 2.2f;          // ~22 m of fall: from 12 m above the camera to well below it
        public const float FallMin = 9f, FallMax = 11f;
        public const int MaxDrops = 6500;
        public const float RatePerRain = 3300f;      // drops/s per unit of rain: light (0.4) ~1300/s, heavy (0.95) ~3100/s
        /// <summary>Layers the drops stop on: Default (town, streets, terrain) and Water.  Not the shore
        /// barriers (8), detail props (9), Ignore Raycast (2: cars, gulls, triggers).</summary>
        public const int CollideMask = (1 << 0) | (1 << 4);

        /// <summary>Configure a rain system (and its splash sub-emitter, created if missing) completely.
        /// Leaves it stopped and cleared with no emission: the caller plays it (runtime) or saves it (editor).</summary>
        public static void Configure(ParticleSystem ps, Material drop, Material ring, int quality = 1)
        {
            if (!ps) return;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var t = ps.transform; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;

            var main = ps.main;
            main.duration = 5; main.loop = true; main.prewarm = false; main.playOnAwake = true;
            main.startDelay = 0; main.startLifetime = Lifetime; main.startSpeed = 0;
            main.startSize3D = false; main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.016f);
            main.startRotation3D = false; main.startRotation = 0; main.flipRotation = 0;
            main.startColor = new Color(0.86f, 0.9f, 0.97f, 0.5f);
            main.gravityModifier = 0; main.simulationSpace = ParticleSystemSimulationSpace.World; main.simulationSpeed = 1;
            main.scalingMode = ParticleSystemScalingMode.Local; main.useUnscaledTime = false;
            main.maxParticles = MaxDrops;
            // the emitter is moved with the camera every frame: never pause or "catch up" when off screen
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
            main.stopAction = ParticleSystemStopAction.None;

            var em = ps.emission; em.enabled = true; em.rateOverTime = 0; em.rateOverDistance = 0; em.burstCount = 0;

            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box;
            sh.position = new Vector3(0, Height, 0); sh.rotation = Vector3.zero; sh.scale = new Vector3(36, 0.2f, 36);
            sh.randomDirectionAmount = 0; sh.sphericalDirectionAmount = 0; sh.randomPositionAmount = 0; sh.alignToDirection = false;

            // falling comes from here (world space) so the box's own orientation can never tip the drops again;
            // SidWeather leans x/z with the wind.  All three axes must share one curve mode.
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            SetFall(ps, Vector3.zero);
            vel.speedModifier = 1;
            var inh = ps.inheritVelocity; inh.enabled = false;
            var lim = ps.limitVelocityOverLifetime; lim.enabled = false;
            var force = ps.forceOverLifetime; force.enabled = false;
            var noise = ps.noise; noise.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = false;
            var rot = ps.rotationOverLifetime; rot.enabled = false;

            // born invisible high above the view, gone softly at the end instead of popping
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Fade(0.08f, 0.9f, 1f);

            var c = ps.collision; c.enabled = true; c.type = ParticleSystemCollisionType.World; c.mode = ParticleSystemCollisionMode.Collision3D;
            c.quality = quality >= 2 ? ParticleSystemCollisionQuality.Medium : ParticleSystemCollisionQuality.Low;
            c.voxelSize = 1f; c.collidesWith = CollideMask; c.enableDynamicColliders = false;
            c.dampen = 1; c.bounce = 0; c.lifetimeLoss = 1; c.minKillSpeed = 0; c.maxKillSpeed = 10000;
            c.radiusScale = 0.2f; c.sendCollisionMessages = false;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 2f; r.velocityScale = 0.025f; r.cameraVelocityScale = 0;
            r.minParticleSize = 0; r.maxParticleSize = 0.01f;     // a drop right at the lens stays a thin streak
            r.sortMode = ParticleSystemSortMode.None; r.sortingFudge = 0;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (drop) r.sharedMaterial = drop;

            // ---- splash: one small ring where a drop lands (half of the drops, so it stays cheap)
            var splash = Splash(ps);
            ConfigureSplash(splash, ring);
            var sub = ps.subEmitters;
            for (int i = sub.subEmittersCount - 1; i >= 0; i--) sub.RemoveSubEmitter(i);
            // (no ring material, no rings: a renderer without one would draw nothing or magenta squares)
            sub.enabled = ring;
            if (ring) sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 0.5f);
        }

        /// <summary>Fall speed with a lean from the wind (m/s, world xz).</summary>
        public static void SetFall(ParticleSystem ps, Vector3 wind)
        {
            var vel = ps.velocityOverLifetime;
            vel.x = new ParticleSystem.MinMaxCurve(wind.x * 0.8f, wind.x * 1.2f);
            vel.y = new ParticleSystem.MinMaxCurve(-FallMax, -FallMin);
            vel.z = new ParticleSystem.MinMaxCurve(wind.z * 0.8f, wind.z * 1.2f);
        }

        static ParticleSystem Splash(ParticleSystem ps)
        {
            var t = ps.transform.Find(SplashName);
            var go = t ? t.gameObject : new GameObject(SplashName);
            go.transform.SetParent(ps.transform, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            go.layer = ps.gameObject.layer;
            var s = go.GetComponent<ParticleSystem>(); if (!s) s = go.AddComponent<ParticleSystem>();
            return s;
        }

        static void ConfigureSplash(ParticleSystem s, Material ring)
        {
            s.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = s.main;
            main.duration = 1; main.loop = false; main.prewarm = false; main.playOnAwake = false;   // only ever triggered by the rain
            main.startDelay = 0; main.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.38f); main.startSpeed = 0;
            main.startSize3D = false; main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new Color(0.86f, 0.9f, 0.97f, 0.55f);
            main.gravityModifier = 0; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 2000;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; main.scalingMode = ParticleSystemScalingMode.Local;
            var em = s.emission; em.enabled = true; em.rateOverTime = 0; em.rateOverDistance = 0;
            em.SetBursts(new[] { new ParticleSystem.Burst(0, 1) });
            var sh = s.shape; sh.enabled = false;
            var vel = s.velocityOverLifetime; vel.enabled = false;
            var col = s.colorOverLifetime; col.enabled = true; col.color = Fade(0.0f, 0.35f, 1f);
            var size = s.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.3f, 0, 2.2f), new Keyframe(1, 1f, 0.2f, 0)));
            var c = s.collision; c.enabled = false;
            var sub = s.subEmitters; sub.enabled = false;
            var r = s.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;   // lies on the puddle / street
            r.sortMode = ParticleSystemSortMode.None; r.minParticleSize = 0; r.maxParticleSize = 0.5f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (ring) r.sharedMaterial = ring;
        }

        /// <summary>White, alpha 0 -> 1 by fadeIn, held until fadeOut, then 0 at the end of the life.</summary>
        static ParticleSystem.MinMaxGradient Fade(float fadeIn, float fadeOut, float peak)
        {
            var g = new Gradient();
            var alpha = fadeIn <= 0
                ? new[] { new GradientAlphaKey(peak, 0), new GradientAlphaKey(peak, fadeOut), new GradientAlphaKey(0, 1) }
                : new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(peak, fadeIn), new GradientAlphaKey(peak, fadeOut), new GradientAlphaKey(0, 1) };
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, alpha);
            return new ParticleSystem.MinMaxGradient(g);
        }
    }
}
