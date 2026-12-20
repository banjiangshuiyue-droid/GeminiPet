using System;

namespace GeminiPet.Core
{
    public readonly struct MotionPose
    {
        public double ScaleX { get; init; }
        public double ScaleY { get; init; }
        public double Angle { get; init; }
        public double TranslateX { get; init; }
        public double TranslateY { get; init; }
    }

    /// <summary>
    /// Frame-rate independent spring physics, subtle look-at mouse parallax, and procedural motion curves.
    /// </summary>
    public class PetPhysicsEngine
    {
        public double BounceVelocity { get; set; }
        public double BounceOffset { get; private set; }
        public double DragTilt { get; private set; }
        public double DragTiltVelocity { get; set; }

        // Smooth look-at cursor parallax (-1..1 normalized)
        public double LookX { get; private set; }
        public double LookY { get; private set; }
        private double _targetLookX;
        private double _targetLookY;

        public bool IsSettled =>
            Math.Abs(BounceVelocity) <= 0.08 &&
            Math.Abs(BounceOffset) <= 0.05 &&
            Math.Abs(DragTiltVelocity) <= 0.08 &&
            Math.Abs(DragTilt) <= 0.05 &&
            Math.Abs(LookX - _targetLookX) <= 0.02 &&
            Math.Abs(LookY - _targetLookY) <= 0.02;

        public void ImpulseBounce(double velocity)
        {
            BounceVelocity = velocity;
        }

        public void ApplyDragVelocityX(double vx)
        {
            DragTiltVelocity += Math.Clamp(-vx * 0.55, -22.0, 22.0);
        }

        /// <summary>
        /// Sets the normalized cursor vector relative to pet center. Outside radius (360px), gently relaxes back to 0.
        /// </summary>
        public void UpdateLookTarget(double relDx, double relDy, bool enabled, double radiusPx = 360.0)
        {
            if (!enabled)
            {
                _targetLookX = 0;
                _targetLookY = 0;
                return;
            }

            double dist = Math.Sqrt(relDx * relDx + relDy * relDy);
            if (dist > radiusPx || dist < 1.0)
            {
                _targetLookX = 0;
                _targetLookY = 0;
                return;
            }

            double falloff = 1.0 - (dist / radiusPx);
            double strength = Math.Clamp(falloff * 1.4, 0.0, 1.0);
            _targetLookX = Math.Clamp(relDx / 180.0, -1.0, 1.0) * strength;
            _targetLookY = Math.Clamp(relDy / 180.0, -1.0, 1.0) * strength;
        }

        public void Step(double dt)
        {
            double stepNorm = dt / 0.016;

            BounceOffset += BounceVelocity * stepNorm;
            BounceVelocity = (BounceVelocity - BounceOffset * 0.24 * stepNorm) * Math.Pow(0.78, stepNorm);
            if (Math.Abs(BounceOffset) < 0.05 && Math.Abs(BounceVelocity) < 0.05)
            {
                BounceOffset = 0;
                BounceVelocity = 0;
            }

            DragTilt += DragTiltVelocity * 0.12 * stepNorm;
            DragTiltVelocity = (DragTiltVelocity - DragTilt * 0.32 * stepNorm) * Math.Pow(0.76, stepNorm);
            DragTilt = Math.Clamp(DragTilt, -24.0, 24.0);
            if (Math.Abs(DragTilt) < 0.05 && Math.Abs(DragTiltVelocity) < 0.05)
            {
                DragTilt = 0;
                DragTiltVelocity = 0;
            }

            double lookLerp = Math.Min(1.0, dt * 8.5);
            LookX += (_targetLookX - LookX) * lookLerp;
            LookY += (_targetLookY - LookY) * lookLerp;
            if (Math.Abs(LookX) < 0.005 && _targetLookX == 0) LookX = 0;
            if (Math.Abs(LookY) < 0.005 && _targetLookY == 0) LookY = 0;
        }

        public MotionPose ComputePose(string state, double time, int peekEdge, int walkDir, float audioPeak)
        {
            double floatX = 0.0;
            double floatY = 0.0;
            double scaleX = 1.0;
            double scaleY = 1.0;
            double angle = DragTilt;

            bool allowLookFollow = state is "idle" or "sit_edge" or "happy" or "think_ai";
            double lookAngle = allowLookFollow ? LookX * 4.2 : 0.0;
            double lookShiftX = allowLookFollow ? LookX * 3.8 : 0.0;
            double lookShiftY = allowLookFollow ? LookY * 2.2 : 0.0;

            switch (state)
            {
                case "sleep":
                {
                    double b = Math.Sin(time * 1.8);
                    scaleY = 1.0 + b * 0.020;
                    scaleX = 1.0 - b * 0.010;
                    floatY = 8.0;
                    break;
                }
                case "drag":
                    angle = DragTilt + Math.Sin(time * 7.5) * 3.0;
                    break;
                case "happy":
                    floatY = -Math.Abs(Math.Sin(time * 6.5)) * 7.5;
                    angle = Math.Sin(time * 6.5) * 3.2 + lookAngle * 0.5;
                    scaleY = 1.02 + Math.Sin(time * 13.0) * 0.02;
                    break;
                case "peek_side":
                    scaleX = peekEdge < 0 ? -1.0 : 1.0;
                    floatY = Math.Sin(time * 2.2) * 2.2;
                    angle = Math.Sin(time * 1.6) * 1.4;
                    break;
                case "sit_edge":
                    floatY = Math.Sin(time * 2.4) * 1.6 + lookShiftY;
                    floatX = lookShiftX;
                    angle = Math.Sin(time * 1.9) * 1.6 + lookAngle;
                    break;
                case "work_hard":
                    floatY = Math.Sin(time * 18.0) * 1.5;
                    angle = Math.Sin(time * 14.0) * 1.3;
                    scaleY = 1.0 + Math.Sin(time * 18.0) * 0.014;
                    break;
                case "music_vibe":
                {
                    double beat = Math.Min(1.0, audioPeak * 2.6);
                    floatY = -beat * 8.5 + Math.Sin(time * 5.2) * 2.2;
                    angle = Math.Sin(time * 4.8) * (3.2 + beat * 4.5);
                    scaleY = 1.0 + beat * 0.04;
                    break;
                }
                case "think_ai":
                    floatY = Math.Sin(time * 3.0) * 4.2 + lookShiftY * 0.5;
                    floatX = lookShiftX * 0.5;
                    angle = Math.Sin(time * 2.2) * 2.0 + lookAngle * 0.5;
                    break;
                case "walk_1":
                case "walk_2":
                    floatY = -Math.Abs(Math.Sin(time * 7.8)) * 4.5;
                    angle = Math.Sin(time * 7.8) * 1.8;
                    scaleX = walkDir > 0 ? -1.0 : 1.0;
                    break;
                default:
                    floatY = Math.Sin(time * 2.0) * 3.8 + lookShiftY;
                    floatX = lookShiftX;
                    angle = Math.Sin(time * 1.3) * 1.1 + DragTilt + lookAngle;
                    scaleY = 1.0 + Math.Sin(time * 2.4) * 0.012;
                    break;
            }

            return new MotionPose
            {
                ScaleX = scaleX,
                ScaleY = scaleY,
                Angle = angle,
                TranslateX = floatX,
                TranslateY = floatY + BounceOffset
            };
        }
    }
}
