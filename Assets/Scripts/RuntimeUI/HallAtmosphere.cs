using UnityEngine;

namespace ShotField.RuntimeUI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class HallAtmosphere : MonoBehaviour
    {
        private const int ParticleLimit = 72;
        private ParticleSystem dust;

        private void Awake()
        {
            dust = GetComponent<ParticleSystem>();
            dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            ConfigureEmitter();
            ConfigureDrift();
        }

        private void OnEnable() => dust.Play(false);

        private void OnDisable()
        {
            if (dust != null) dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void ConfigureEmitter()
        {
            var main = dust.main;
            main.duration = 16f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = false;
            main.maxParticles = ParticleLimit;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(11f, 16f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.016f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.94f, 0.78f, 0.53f, 0.22f), new Color(1f, 0.89f, 0.68f, 0.40f));

            var emitter = dust.emission;
            emitter.enabled = true;
            emitter.rateOverTime = 4.5f;

            var shape = dust.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.90f, 1.95f, 1.70f);
        }

        private void ConfigureDrift()
        {
            var motion = dust.velocityOverLifetime;
            motion.enabled = true;
            motion.space = ParticleSystemSimulationSpace.Local;
            motion.x = new ParticleSystem.MinMaxCurve(-0.013f, 0.017f);
            motion.y = new ParticleSystem.MinMaxCurve(-0.018f, 0.013f);
            motion.z = new ParticleSystem.MinMaxCurve(-0.010f, 0.016f);

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.22f),
                        new GradientAlphaKey(0.75f, 0.72f), new GradientAlphaKey(0f, 1f) });
            var color = dust.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(gradient);
        }
    }
}
