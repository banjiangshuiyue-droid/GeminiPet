using System;
using System.IO;
using System.Text.Json;
using GeminiPet.Core;
using GeminiPet.Platform;
using GeminiPet.Skins;
using Xunit;

namespace GeminiPet.Tests
{
    public class Phase3VisualDropTests
    {
        [Fact]
        public void SkinManager_Parses_V1_String_And_V2_Frames_And_SpriteSheet()
        {
            using JsonDocument d1 = JsonDocument.Parse("\"idle.png\"");
            PoseAnimationSpec? s1 = SkinManager.ParsePoseElement(d1.RootElement);
            Assert.NotNull(s1);
            Assert.Single(s1!.Frames!);
            Assert.Equal("idle.png", s1.Frames![0]);

            using JsonDocument d2 = JsonDocument.Parse("""{"frames":["w1.png","w2.png"],"fps":8,"loop":true}""");
            PoseAnimationSpec? s2 = SkinManager.ParsePoseElement(d2.RootElement);
            Assert.NotNull(s2);
            Assert.Equal(2, s2!.Frames!.Count);
            Assert.Equal(8.0, s2.Fps);
            Assert.True(s2.Loop);

            using JsonDocument d3 = JsonDocument.Parse("""{"spriteSheet":"sheet.png","cols":4,"rows":2,"frameCount":6,"fps":10,"loop":false}""");
            PoseAnimationSpec? s3 = SkinManager.ParsePoseElement(d3.RootElement);
            Assert.NotNull(s3);
            Assert.Equal("sheet.png", s3!.SpriteSheet);
            Assert.Equal(4, s3.Cols);
            Assert.Equal(2, s3.Rows);
            Assert.Equal(6, s3.FrameCount);
            Assert.False(s3.Loop);
        }

        [Fact]
        public void BlinkController_Respects_Skin_Capability_And_Triggers_Naturally()
        {
            var blink = new BlinkController();
            var rng = new Random(123);

            // Skin without blink pose never blinks
            Assert.False(blink.IsBlinking(5.0, enabled: true, skinHasBlink: false, state: "idle", rng));

            // With blink pose, triggers at t >= 3.8s and ends after ~125ms
            Assert.False(blink.IsBlinking(1.0, enabled: true, skinHasBlink: true, state: "idle", rng));
            Assert.True(blink.IsBlinking(4.0, enabled: true, skinHasBlink: true, state: "idle", rng));
            Assert.False(blink.IsBlinking(4.2, enabled: true, skinHasBlink: true, state: "idle", rng));
        }

        [Fact]
        public void Physics_LookAt_Tilts_Toward_Nearby_Cursor_And_Relaxes_When_Far()
        {
            var physics = new PetPhysicsEngine();

            physics.UpdateLookTarget(relDx: 150, relDy: 20, enabled: true);
            for (int i = 0; i < 30; i++) physics.Step(0.016);

            MotionPose pose = physics.ComputePose("idle", time: 0.0, peekEdge: 0, walkDir: -1, audioPeak: 0f);
            Assert.True(pose.Angle > 1.0);
            Assert.True(pose.TranslateX > 1.0);

            // Move cursor outside 360px radius -> relaxes back to ~0
            physics.UpdateLookTarget(relDx: 600, relDy: 0, enabled: true);
            for (int i = 0; i < 60; i++) physics.Step(0.016);
            Assert.InRange(physics.LookX, -0.05, 0.05);
        }

        [Fact]
        public void FileDropHandler_Classifies_And_Safely_Truncates_Large_Text()
        {
            Assert.Equal(DroppedFileKind.Image, FileDropHandler.ClassifyExtension("demo.PNG"));
            Assert.Equal(DroppedFileKind.Text, FileDropHandler.ClassifyExtension("Program.cs"));
            Assert.Equal(DroppedFileKind.Unsupported, FileDropHandler.ClassifyExtension("movie.mp4"));

            string tmp = Path.Combine(Path.GetTempPath(), "geminipet_drop_" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                File.WriteAllText(tmp, new string('A', FileDropHandler.MaxTextChars + 500));
                DroppedFilePayload res = FileDropHandler.LoadFile(tmp);
                Assert.Equal(DroppedFileKind.Text, res.Kind);
                Assert.True(res.TextTruncated);
                Assert.Equal(FileDropHandler.MaxTextChars, res.TextContent!.Length);
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }
    }
}
