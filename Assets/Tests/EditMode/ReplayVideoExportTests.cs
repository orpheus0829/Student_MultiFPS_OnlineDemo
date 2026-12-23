using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;

namespace GunDemo.Tests
{
    public sealed class ReplayVideoExportTests
    {
        private string _path;

        [SetUp]
        public void SetUp()
        {
            _path = Path.Combine(Path.GetTempPath(), "GunDemoReplayVideo_" +
                Guid.NewGuid().ToString("N") + ".avi");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path)) File.Delete(_path);
        }

        [Test]
        public void AviContainsIndexedMjpegAndStereoPcmWithAccurateDurationsAndChunkPadding()
        {
            Type type = Type.GetType("ReplayAviWriter, Assembly-CSharp", true);
            object writer = Activator.CreateInstance(type, _path, 320, 180, 24, 48000);
            using ((IDisposable)writer)
            {
                type.GetMethod("WriteFrame").Invoke(writer, new object[] { new byte[] { 1, 2, 3 } });
                type.GetMethod("WriteAudio").Invoke(writer, new object[] { new byte[8000], 0, 8000 });
                type.GetMethod("WriteFrame").Invoke(writer, new object[] { new byte[] { 4, 5 } });
                type.GetMethod("WriteAudio").Invoke(writer, new object[] { new byte[8000], 0, 8000 });
            }
            byte[] bytes = File.ReadAllBytes(_path);
            Assert.That(Tag(bytes, 0), Is.EqualTo("RIFF"));
            Assert.That(BitConverter.ToUInt32(bytes, 4), Is.EqualTo(bytes.Length - 8));
            Assert.That(Tag(bytes, 8), Is.EqualTo("AVI "));
            List<int> headers = FindChunks(bytes, "strh");
            Assert.That(headers.Count, Is.EqualTo(2));
            Assert.That(Tag(bytes, headers[0] + 8), Is.EqualTo("vids"));
            Assert.That(Tag(bytes, headers[0] + 12), Is.EqualTo("MJPG"));
            Assert.That(BitConverter.ToUInt32(bytes, headers[0] + 40), Is.EqualTo(2));
            Assert.That(Tag(bytes, headers[1] + 8), Is.EqualTo("auds"));
            Assert.That(BitConverter.ToUInt32(bytes, headers[1] + 28), Is.EqualTo(4));
            Assert.That(BitConverter.ToUInt32(bytes, headers[1] + 32), Is.EqualTo(192000));
            Assert.That(BitConverter.ToUInt32(bytes, headers[1] + 40), Is.EqualTo(4000));
            Assert.That(BitConverter.ToUInt32(bytes, headers[1] + 52), Is.EqualTo(4));
            int movie = -1;
            int index = FindChunks(bytes, "idx1")[0];
            for (int i = 0; i < bytes.Length - 4; i++)
                if (Tag(bytes, i) == "movi") { movie = i; break; }
            Assert.That(movie, Is.GreaterThan(0));
            Assert.That(BitConverter.ToUInt32(bytes, index + 4), Is.EqualTo(64));
            for (int i = 0; i < 4; i++)
            {
                int entry = index + 8 + i * 16;
                int offset = checked((int)BitConverter.ToUInt32(bytes, entry + 8));
                uint size = BitConverter.ToUInt32(bytes, entry + 12);
                Assert.That(Tag(bytes, movie + offset), Is.EqualTo(Tag(bytes, entry)));
                Assert.That(BitConverter.ToUInt32(bytes, movie + offset + 4), Is.EqualTo(size));
                Assert.That((movie + offset) % 2, Is.Zero);
            }
            Assert.That(BitConverter.ToUInt32(bytes, index + 16), Is.EqualTo(4));
        }

        [Test]
        public void AviRejectsPartialStereoSamplesWithoutCorruptingFollowingChunks()
        {
            Type type = Type.GetType("ReplayAviWriter, Assembly-CSharp", true);
            object writer = Activator.CreateInstance(type, _path, 320, 180, 24, 48000);
            using ((IDisposable)writer)
            {
                TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() =>
                    type.GetMethod("WriteAudio").Invoke(writer, new object[] { new byte[3], 0, 3 }));
                Assert.That(exception.InnerException, Is.TypeOf<ArgumentException>());
                type.GetMethod("WriteFrame").Invoke(writer, new object[] { new byte[] { 1, 2 } });
            }
            byte[] bytes = File.ReadAllBytes(_path);
            int index = FindChunks(bytes, "idx1")[0];
            Assert.That(BitConverter.ToUInt32(bytes, index + 4), Is.EqualTo(16));
            Assert.That(Tag(bytes, index + 8), Is.EqualTo("00dc"));
        }

        private static List<int> FindChunks(byte[] bytes, string tag)
        {
            List<int> result = new List<int>();
            ReadChunks(bytes, 12, bytes.Length, tag, result);
            return result;
        }

        private static void ReadChunks(byte[] bytes, int start, int end, string tag, List<int> result)
        {
            int position = start;
            while (position + 8 <= end)
            {
                string id = Tag(bytes, position);
                int length = checked((int)BitConverter.ToUInt32(bytes, position + 4));
                int next = checked(position + 8 + length + (length & 1));
                Assert.That(next, Is.LessThanOrEqualTo(end), "Malformed RIFF chunk " + id);
                if (id == tag) result.Add(position);
                if (id == "LIST") ReadChunks(bytes, position + 12, position + 8 + length, tag, result);
                position = next;
            }
            Assert.That(position, Is.EqualTo(end));
        }

        private static string Tag(byte[] bytes, int offset)
        {
            return Encoding.ASCII.GetString(bytes, offset, 4);
        }
    }
}
