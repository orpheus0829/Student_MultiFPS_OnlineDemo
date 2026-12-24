using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Net;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class NetworkFoundationTests
    {
        [Test]
        public void Crc8MatchesKnownVector()
        {
            byte[] data = Encoding.ASCII.GetBytes("123456789");
            Assert.That(Static("RoomCodeCodec", "ComputeCrc8", data, 0, data.Length), Is.EqualTo((byte)0xF4));
        }

        [Test]
        public void PayloadUsesBigEndianPortAndCrc8()
        {
            IPAddress address = IPAddress.Parse("192.168.1.23");
            byte[] payload = (byte[])Static("RoomCodeCodec", "EncodePayload", address, (ushort)27777);
            Assert.That(payload, Is.Not.Null);
            Assert.That(payload.Length, Is.EqualTo(7));
            Assert.That(payload[0], Is.EqualTo((byte)192));
            Assert.That(payload[1], Is.EqualTo((byte)168));
            Assert.That(payload[2], Is.EqualTo((byte)1));
            Assert.That(payload[3], Is.EqualTo((byte)23));
            Assert.That(payload[4], Is.EqualTo((byte)((27777 >> 8) & 0xFF)));
            Assert.That(payload[5], Is.EqualTo((byte)(27777 & 0xFF)));
            Assert.That(payload[6], Is.EqualTo((byte)Static("RoomCodeCodec", "ComputeCrc8", payload, 0, 6)));
        }

        [TestCase("127.0.0.1", 27777)]
        [TestCase("0.0.0.1", 1)]
        [TestCase("255.255.255.254", 65535)]
        [TestCase("10.0.0.5", 27777)]
        public void RoomCodeRoundTripsAddressAndPort(string addressText, int portValue)
        {
            IPAddress address = IPAddress.Parse(addressText);
            ushort port = (ushort)portValue;
            string code = (string)Static("RoomCodeCodec", "Encode", address, port);
            Assert.That(code.Length, Is.EqualTo(14));
            Assert.That(code[4], Is.EqualTo('-'));
            Assert.That(code[9], Is.EqualTo('-'));
            object[] args = { code, null, (ushort)0, EnumValue("RoomCodeError", "None") };
            Assert.That(Static("RoomCodeCodec", "TryDecode", args), Is.True);
            Assert.That(args[3].ToString(), Is.EqualTo("None"));
            Assert.That(args[1], Is.EqualTo(address));
            Assert.That(args[2], Is.EqualTo(port));
        }

        [Test]
        public void RoomCodeAcceptsLowercaseSeparatorsAndLookalikes()
        {
            IPAddress address = IPAddress.Parse("192.168.0.10");
            string compact = (string)Static("RoomCodeCodec", "EncodeCompact", address, (ushort)27777);
            string noisy = compact.ToLowerInvariant().Replace('0', 'o').Replace('1', 'l');
            noisy = noisy.Substring(0, 4) + " - " + noisy.Substring(4, 4) + " " + noisy.Substring(8);
            Assert.That(Static("RoomCodeCodec", "Normalize", noisy), Is.EqualTo(compact));
            object[] args = { noisy, null, (ushort)0 };
            Assert.That(Static("RoomCodeCodec", "TryDecode", args), Is.True);
            Assert.That(args[1], Is.EqualTo(address));
            Assert.That(args[2], Is.EqualTo((ushort)27777));
        }

        [Test]
        public void RoomCodeRejectsWrongLength()
        {
            object[] args = { "ABCD", null, (ushort)0, EnumValue("RoomCodeError", "None") };
            Assert.That(Static("RoomCodeCodec", "TryDecode", args), Is.False);
            Assert.That(args[3].ToString(), Is.EqualTo("InvalidLength"));
            object[] emptyArgs = { string.Empty, null, (ushort)0, EnumValue("RoomCodeError", "None") };
            Assert.That(Static("RoomCodeCodec", "TryDecode", emptyArgs), Is.False);
            Assert.That(emptyArgs[3].ToString(), Is.EqualTo("InvalidLength"));
        }

        [Test]
        public void RoomCodeRejectsInvalidCharacter()
        {
            object[] args = { "0123456789AU", null, (ushort)0, EnumValue("RoomCodeError", "None") };
            Assert.That(Static("RoomCodeCodec", "TryDecode", args), Is.False);
            Assert.That(args[3].ToString(), Is.EqualTo("InvalidCharacter"));
        }

        [Test]
        public void RoomCodeRejectsChecksumMismatch()
        {
            string compact = (string)Static("RoomCodeCodec", "EncodeCompact", IPAddress.Parse("192.168.1.23"), (ushort)27777);
            char replacement = compact[compact.Length - 1] == '0' ? '1' : '0';
            string tampered = compact.Substring(0, compact.Length - 1) + replacement;
            object[] args = { tampered, null, (ushort)0, EnumValue("RoomCodeError", "None") };
            Assert.That(Static("RoomCodeCodec", "TryDecode", args), Is.False);
            Assert.That(args[3].ToString(), Is.EqualTo("ChecksumMismatch"));
        }

        [Test]
        public void RoomCodeRejectsInvalidAddressAndPort()
        {
            Assert.That(Static("RoomCodeCodec", "IsValidAddress", IPAddress.Any), Is.False);
            Assert.That(Static("RoomCodeCodec", "IsValidAddress", IPAddress.Broadcast), Is.False);
            Assert.That(Static("RoomCodeCodec", "IsValidAddress", IPAddress.IPv6Loopback), Is.False);
            Assert.That(Static("RoomCodeCodec", "EncodePayload", IPAddress.Any, (ushort)27777), Is.Null);
            Assert.That(Static("RoomCodeCodec", "EncodePayload", IPAddress.Parse("192.168.1.23"), (ushort)0), Is.Null);
            Assert.That(Static("RoomCodeCodec", "EncodeCompact", IPAddress.Any, (ushort)27777), Is.Empty);
            byte[] payload = (byte[])Static("RoomCodeCodec", "EncodePayload", IPAddress.Parse("192.168.1.23"), (ushort)27777);
            payload[4] = 0;
            payload[5] = 0;
            payload[6] = (byte)Static("RoomCodeCodec", "ComputeCrc8", payload, 0, 6);
            object[] args = { payload, 0, null, (ushort)0 };
            Assert.That(Static("RoomCodeCodec", "TryDecodePayload", args), Is.False);
        }

        [Test]
        public void RoomCodeFormatsInputAndDisplay()
        {
            Assert.That(Static("RoomCodeCodec", "FormatCompact", "0123456789AB"), Is.EqualTo("0123-4567-89AB"));
            Assert.That(Static("RoomCodeCodec", "FormatInput", "ab12-cd34"), Is.EqualTo("AB12-CD34"));
            Assert.That(Static("RoomCodeCodec", "FormatInput", "ab12cd34ef56gh"), Is.EqualTo("AB12-CD34-EF56"));
            Assert.That(Static("RoomCodeCodec", "FormatInput", "ab12!cd34"), Is.EqualTo("AB12-CD34"));
            Assert.That(Static("RoomCodeCodec", "FormatInput", string.Empty), Is.EqualTo(string.Empty));
            Assert.That(Static("RoomCodeCodec", "FormatInput", "u"), Is.EqualTo(string.Empty));
        }

        [Test]
        public void NetWriterAndReaderRoundTripPrimitives()
        {
            object writer = New("NetWriter", 8);
            Instance(writer, "WriteByte", (byte)0x7F);
            Instance(writer, "WriteBool", true);
            Instance(writer, "WriteBool", false);
            Instance(writer, "WriteUInt16", (ushort)0xABCD);
            Instance(writer, "WriteInt16", (short)-12345);
            Instance(writer, "WriteUInt32", 0xDEADBEEFu);
            Instance(writer, "WriteInt32", -123456789);
            Instance(writer, "WriteUInt64", 0x0102030405060708UL);
            Instance(writer, "WriteFloat", 3.5f);
            Instance(writer, "WriteVector2", new Vector2(1.25f, -2.5f));
            Instance(writer, "WriteVector3", new Vector3(1f, 2f, 3f));
            Instance(writer, "WriteString", "你好Fading_Zone");
            Instance(writer, "WriteString", string.Empty);
            byte[] data = (byte[])Instance(writer, "ToArray");

            object reader = New("NetReader", data);
            Assert.That(Instance(reader, "ReadByte"), Is.EqualTo((byte)0x7F));
            Assert.That(Instance(reader, "ReadBool"), Is.True);
            Assert.That(Instance(reader, "ReadBool"), Is.False);
            Assert.That(Instance(reader, "ReadUInt16"), Is.EqualTo((ushort)0xABCD));
            Assert.That(Instance(reader, "ReadInt16"), Is.EqualTo((short)-12345));
            Assert.That(Instance(reader, "ReadUInt32"), Is.EqualTo(0xDEADBEEFu));
            Assert.That(Instance(reader, "ReadInt32"), Is.EqualTo(-123456789));
            Assert.That(Instance(reader, "ReadUInt64"), Is.EqualTo(0x0102030405060708UL));
            Assert.That(Instance(reader, "ReadFloat"), Is.EqualTo(3.5f));
            Assert.That(Instance(reader, "ReadVector2"), Is.EqualTo(new Vector2(1.25f, -2.5f)));
            Assert.That(Instance(reader, "ReadVector3"), Is.EqualTo(new Vector3(1f, 2f, 3f)));
            Assert.That(Instance(reader, "ReadString", 256), Is.EqualTo("你好Fading_Zone"));
            Assert.That(Instance(reader, "ReadString", 256), Is.EqualTo(string.Empty));
            Assert.That(Get(reader, "Failed"), Is.False);
            Assert.That(Get(reader, "Remaining"), Is.Zero);
        }

        [Test]
        public void NetWriterUsesLittleEndianLayout()
        {
            object writer = New("NetWriter", 16);
            Instance(writer, "WriteUInt16", (ushort)0x1234);
            Instance(writer, "WriteUInt32", 0x01020304u);
            byte[] data = (byte[])Instance(writer, "ToArray");
            Assert.That(data, Is.EqualTo(new byte[] { 0x34, 0x12, 0x04, 0x03, 0x02, 0x01 }));
            Instance(writer, "Reset");
            Assert.That(Get(writer, "Length"), Is.Zero);
        }

        [Test]
        public void NetReaderTruncatedDataFailsWithoutException()
        {
            object reader = New("NetReader", new byte[] { 0x01 });
            Assert.That(Instance(reader, "ReadUInt32"), Is.Zero);
            Assert.That(Get(reader, "Failed"), Is.True);
            Assert.That(Instance(reader, "ReadByte"), Is.Zero);

            object writer = New("NetWriter", 16);
            Instance(writer, "WriteUInt16", (ushort)10);
            Instance(writer, "WriteByte", (byte)1);
            object stringReader = New("NetReader", (byte[])Instance(writer, "ToArray"));
            Assert.That(Instance(stringReader, "ReadString", 256), Is.EqualTo(string.Empty));
            Assert.That(Get(stringReader, "Failed"), Is.True);

            object emptyReader = New("NetReader", (object)null);
            Assert.That(Get(emptyReader, "Failed"), Is.True);
            Assert.That(Get(emptyReader, "Remaining"), Is.Zero);
        }

        [Test]
        public void NetReaderTruncatesStringToMaxLength()
        {
            object writer = New("NetWriter", 16);
            Instance(writer, "WriteString", "ABCDEFGHIJ");
            object reader = New("NetReader", (byte[])Instance(writer, "ToArray"));
            Assert.That(Instance(reader, "ReadString", 4), Is.EqualTo("ABCD"));
            Assert.That(Get(reader, "Failed"), Is.False);
        }

        [Test]
        public void TcpFrameCarriesLengthTypeAndPayload()
        {
            byte[] payload = { 0xAA, 0xBB, 0xCC };
            byte[] frame = (byte[])Static("NetProtocol", "BuildTcpFrame", EnumValue("NetMessageId", "Hello"), payload);
            Assert.That(frame.Length, Is.EqualTo(6));
            Assert.That(frame[0], Is.EqualTo((byte)4));
            Assert.That(frame[1], Is.EqualTo((byte)0));
            Assert.That(frame[2], Is.EqualTo(Convert.ToByte(EnumValue("NetMessageId", "Hello"))));
            Assert.That(frame[3], Is.EqualTo((byte)0xAA));
            Assert.That(frame[4], Is.EqualTo((byte)0xBB));
            Assert.That(frame[5], Is.EqualTo((byte)0xCC));
            byte[] emptyFrame = (byte[])Static("NetProtocol", "BuildTcpFrame", EnumValue("NetMessageId", "Heartbeat"), null);
            Assert.That(emptyFrame.Length, Is.EqualTo(3));
            Assert.That(emptyFrame[0], Is.EqualTo((byte)1));
        }

        [Test]
        public void UdpPacketCarriesHeaderAndParticipantKey()
        {
            byte[] payload = { 1, 2, 3 };
            object messageId = EnumValue("NetMessageId", "InputState");
            byte[] packet = (byte[])Static("NetProtocol", "BuildUdpPacket", messageId, (ushort)0x1234, (byte)7, payload);
            Assert.That(packet.Length, Is.EqualTo(8 + payload.Length));
            Assert.That(packet[0], Is.EqualTo((byte)0x46));
            Assert.That(packet[1], Is.EqualTo((byte)0x5A));
            Assert.That(packet[4], Is.EqualTo(Convert.ToByte(messageId)));
            Assert.That(packet[5], Is.EqualTo((byte)7));
            Assert.That(packet[6], Is.EqualTo((byte)0x34));
            Assert.That(packet[7], Is.EqualTo((byte)0x12));
            object[] args = { packet, packet.Length, Activator.CreateInstance(RuntimeType("NetUdpPacket")) };
            Assert.That(Static("NetProtocol", "TryParseUdpPacket", args), Is.True);
            object parsed = args[2];
            Assert.That(Get(parsed, "Type").ToString(), Is.EqualTo("InputState"));
            Assert.That(Get(parsed, "Flags"), Is.EqualTo((byte)7));
            Assert.That(Get(parsed, "ParticipantKey"), Is.EqualTo((ushort)0x1234));
            Assert.That(Get(parsed, "Payload"), Is.EqualTo(payload));

            byte[] badMagic = (byte[])packet.Clone();
            badMagic[0] = 0;
            Assert.That(TryParseUdp(badMagic, badMagic.Length), Is.False);
            byte[] badVersion = (byte[])packet.Clone();
            badVersion[2] = 99;
            Assert.That(TryParseUdp(badVersion, badVersion.Length), Is.False);
            byte[] oversized = new byte[1200 + 1];
            Assert.That(TryParseUdp(oversized, oversized.Length), Is.False);
            Assert.That(TryParseUdp(packet, 8 - 1), Is.False);
        }

        [Test]
        public void HelloRoundTripsAllFields()
        {
            object hello = New("NetHelloMessage", (ushort)1, "1.0.0", "小明", "character.anbi", 0x1122334455667788UL);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeHello", hello);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeHello", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "ProtocolVersion"), Is.EqualTo((ushort)1));
            Assert.That(Get(decoded, "AppVersion"), Is.EqualTo("1.0.0"));
            Assert.That(Get(decoded, "PlayerName"), Is.EqualTo("小明"));
            Assert.That(Get(decoded, "ModelId"), Is.EqualTo("character.anbi"));
            Assert.That(Get(decoded, "ClientNonce"), Is.EqualTo(0x1122334455667788UL));
            object[] truncated = { payload, 0, payload.Length - 1, null };
            Assert.That(Static("NetProtocol", "TryDecodeHello", truncated), Is.False);
            object[] empty = { payload, 0, 0, null };
            Assert.That(Static("NetProtocol", "TryDecodeHello", empty), Is.False);
        }

        [Test]
        public void HelloLimitsOverlongFields()
        {
            string longName = new string('名', 24 + 10);
            object hello = New("NetHelloMessage", (ushort)1, "1.0.0", longName, "character.anbi", 1UL);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeHello", hello);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeHello", args), Is.True);
            Assert.That(((string)Get(args[3], "PlayerName")).Length, Is.EqualTo(24));
        }

        [Test]
        public void WelcomeRoundTripsRoster()
        {
            Array roster = CreateRoster();
            object welcome = New("NetWelcomeMessage", "p01", "host", "测试房间", EnumValue("NetRoomPhase", "Lobby"), (ushort)7, roster);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeWelcome", welcome);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeWelcome", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "YourParticipantId"), Is.EqualTo("p01"));
            Assert.That(Get(decoded, "HostParticipantId"), Is.EqualTo("host"));
            Assert.That(Get(decoded, "RoomName"), Is.EqualTo("测试房间"));
            Assert.That(Get(decoded, "Phase").ToString(), Is.EqualTo("Lobby"));
            Assert.That(Get(decoded, "YourKey"), Is.EqualTo((ushort)7));
            IList decodedRoster = (IList)Get(decoded, "Roster");
            Assert.That(decodedRoster.Count, Is.EqualTo(2));
            Assert.That(Get(decodedRoster[0], "IsHost"), Is.True);
            Assert.That(Get(decodedRoster[1], "LatencyMs"), Is.EqualTo((ushort)34));
            object[] truncated = { payload, 0, payload.Length - 2, null };
            Assert.That(Static("NetProtocol", "TryDecodeWelcome", truncated), Is.False);
        }

        [Test]
        public void RejectedRoomInfoAndRosterMessagesRoundTrip()
        {
            byte[] rejected = (byte[])Static("NetProtocol", "EncodeRejected", EnumValue("NetRejectReason", "RoomFull"));
            object[] rejectedArgs = { rejected, 0, rejected.Length, EnumValue("NetRejectReason", "ProtocolError") };
            Assert.That(Static("NetProtocol", "TryDecodeRejected", rejectedArgs), Is.True);
            Assert.That(rejectedArgs[3].ToString(), Is.EqualTo("RoomFull"));
            object[] nullRejected = { null, 0, 0, EnumValue("NetRejectReason", "ProtocolError") };
            Assert.That(Static("NetProtocol", "TryDecodeRejected", nullRejected), Is.False);

            byte[] query = (byte[])Static("NetProtocol", "EncodeRoomInfoQuery", (ushort)1);
            object[] queryArgs = { query, 0, query.Length, (ushort)0 };
            Assert.That(Static("NetProtocol", "TryDecodeRoomInfoQuery", queryArgs), Is.True);
            Assert.That(queryArgs[3], Is.EqualTo((ushort)1));
            object[] shortQuery = { new byte[1], 0, 1, (ushort)0 };
            Assert.That(Static("NetProtocol", "TryDecodeRoomInfoQuery", shortQuery), Is.False);

            object info = New("NetRoomInfoMessage", "大厅房间", EnumValue("NetRoomPhase", "MatchInProgress"), (byte)4, (byte)10);
            byte[] infoPayload = (byte[])Static("NetProtocol", "EncodeRoomInfo", info);
            object[] infoArgs = { infoPayload, 0, infoPayload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeRoomInfo", infoArgs), Is.True);
            object decoded = infoArgs[3];
            Assert.That(Get(decoded, "RoomName"), Is.EqualTo("大厅房间"));
            Assert.That(Get(decoded, "Phase").ToString(), Is.EqualTo("MatchInProgress"));
            Assert.That(Get(decoded, "PlayerCount"), Is.EqualTo((byte)4));
            Assert.That(Get(decoded, "MaxPlayers"), Is.EqualTo((byte)10));

            byte[] rosterPayload = (byte[])Static("NetProtocol", "EncodeRosterUpdate", CreateRoster());
            object[] rosterArgs = { rosterPayload, 0, rosterPayload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeRosterUpdate", rosterArgs), Is.True);
            IList decodedRoster = (IList)rosterArgs[3];
            Assert.That(decodedRoster.Count, Is.EqualTo(2));
            Assert.That(Get(decodedRoster[1], "DisplayName"), Is.EqualTo("玩家0001"));
            Assert.That(Get(decodedRoster[1], "ModelId"), Is.EqualTo("character.belle"));
            Assert.That(Get(decodedRoster[1], "LatencyMs"), Is.EqualTo((ushort)34));
        }

        [Test]
        public void UdpBindMessagesRoundTrip()
        {
            byte[] bind = (byte[])Static("NetProtocol", "EncodeUdpBind", (ushort)9, "p01");
            object[] bindArgs = { bind, 0, bind.Length, (ushort)0, null };
            Assert.That(Static("NetProtocol", "TryDecodeUdpBind", bindArgs), Is.True);
            Assert.That(bindArgs[3], Is.EqualTo((ushort)9));
            Assert.That(bindArgs[4], Is.EqualTo("p01"));
            byte[] ack = (byte[])Static("NetProtocol", "EncodeUdpBindAck", (ushort)9);
            object[] ackArgs = { ack, 0, ack.Length, (ushort)0 };
            Assert.That(Static("NetProtocol", "TryDecodeUdpBindAck", ackArgs), Is.True);
            Assert.That(ackArgs[3], Is.EqualTo((ushort)9));
            object[] shortAck = { new byte[1], 0, 1, (ushort)0 };
            Assert.That(Static("NetProtocol", "TryDecodeUdpBindAck", shortAck), Is.False);
        }

        [Test]
        public void LanBroadcastRoundTripsAndRejectsTampering()
        {
            IPAddress address = IPAddress.Parse("192.168.1.50");
            byte[] codePayload = (byte[])Static("RoomCodeCodec", "EncodePayload", address, (ushort)27777);
            string code = (string)Static("RoomCodeCodec", "EncodeCompactFromPayload", codePayload, 0);
            object info = New("LanRoomBroadcastInfo", codePayload, code, "小明的房间", EnumValue("NetRoomPhase", "Lobby"), (byte)3, (byte)10);
            byte[] data = (byte[])Static("LanRoomBroadcastCodec", "Encode", info);
            Assert.That(data, Is.Not.Null);
            object[] decodeArgs = { data, data.Length, null };
            Assert.That(Static("LanRoomBroadcastCodec", "TryDecode", decodeArgs), Is.True);
            object decoded = decodeArgs[2];
            Assert.That(Get(decoded, "RoomCode"), Is.EqualTo(code));
            Assert.That(Get(decoded, "RoomName"), Is.EqualTo("小明的房间"));
            Assert.That(Get(decoded, "Phase").ToString(), Is.EqualTo("Lobby"));
            Assert.That(Get(decoded, "PlayerCount"), Is.EqualTo((byte)3));
            Assert.That(Get(decoded, "MaxPlayers"), Is.EqualTo((byte)10));
            object[] payloadArgs = { Get(decoded, "Payload"), 0, null, (ushort)0 };
            Assert.That(Static("RoomCodeCodec", "TryDecodePayload", payloadArgs), Is.True);
            Assert.That(payloadArgs[2], Is.EqualTo(address));
            Assert.That(payloadArgs[3], Is.EqualTo((ushort)27777));

            byte[] badCrc = (byte[])data.Clone();
            badCrc[10] ^= 0xFF;
            Assert.That(TryDecodeBroadcast(badCrc), Is.False);
            byte[] badMagic = (byte[])data.Clone();
            badMagic[1] = 0;
            Assert.That(TryDecodeBroadcast(badMagic), Is.False);
            object[] shortArgs = { data, 8, null };
            Assert.That(Static("LanRoomBroadcastCodec", "TryDecode", shortArgs), Is.False);
            object badInfo = New("LanRoomBroadcastInfo", new byte[3], code, "坏", EnumValue("NetRoomPhase", "Lobby"), (byte)1, (byte)10);
            Assert.That(Static("LanRoomBroadcastCodec", "Encode", badInfo), Is.Null);
        }

        [Test]
        public void LanBrowserListsAllRoomsWhenFilterEmpty()
        {
            object browser = CreateBrowser("Lan");
            long now = 1000L;
            ApplyLan(browser, "192.168.1.10", "Alice 的房间", 1, 10, "Lobby", now);
            ApplyLan(browser, "192.168.1.11", "Bob 的房间", 4, 10, "Lobby", now);
            IList visible = Visible(browser);
            Assert.That(visible.Count, Is.EqualTo(2));
            Assert.That(Get(visible[0], "RoomName"), Is.EqualTo("Alice 的房间"));
            Assert.That(Get(visible[1], "RoomName"), Is.EqualTo("Bob 的房间"));
            Assert.That(Get(visible[0], "IsJoinable"), Is.True);
            Assert.That(Get(visible[0], "StatusText"), Is.EqualTo("等待中"));
        }

        [Test]
        public void LanBrowserFiltersByRoomNameAndCodeCharacters()
        {
            object browser = CreateBrowser("Lan");
            long now = 1000L;
            object alice = CreateBroadcast("192.168.1.10", "Alice 的房间", 1, 10, "Lobby");
            object bob = CreateBroadcast("192.168.1.11", "Bob 的房间", 4, 10, "MatchInProgress");
            Instance(browser, "ApplyLanBroadcast", alice, now);
            Instance(browser, "ApplyLanBroadcast", bob, now);

            Instance(browser, "SetFilter", "alice");
            IList visible = Visible(browser);
            Assert.That(visible.Count, Is.EqualTo(1));
            Assert.That(Get(visible[0], "RoomName"), Is.EqualTo("Alice 的房间"));

            Instance(browser, "SetFilter", "不存在");
            Assert.That(Visible(browser).Count, Is.Zero);

            string code = (string)Get(alice, "RoomCode");
            string bobCode = (string)Get(bob, "RoomCode");
            string formatted = code.ToLowerInvariant().Substring(0, 4) + "-" + code.ToLowerInvariant().Substring(4, 4) + " " + code.ToLowerInvariant().Substring(8);
            Instance(browser, "SetFilter", formatted);
            visible = Visible(browser);
            Assert.That(visible.Count, Is.EqualTo(1));
            Assert.That(Get(visible[0], "RoomCode"), Is.EqualTo(code));
            string partial = code.Substring(0, 3);
            Instance(browser, "SetFilter", partial);
            visible = Visible(browser);
            bool containsAlice = false;
            for (int i = 0; i < visible.Count; i++)
            {
                string visibleCode = (string)Get(visible[i], "RoomCode");
                if (visibleCode == code)
                {
                    containsAlice = true;
                }
                Assert.That(visibleCode.Contains(partial), Is.True);
                Assert.That(visibleCode == code || visibleCode == bobCode, Is.True);
            }
            Assert.That(containsAlice, Is.True);

            Instance(browser, "SetFilter", "UUUU");
            Assert.That(Visible(browser).Count, Is.Zero);
        }

        [Test]
        public void LanBrowserPrunesExpiredEntries()
        {
            object browser = CreateBrowser("Lan");
            ApplyLan(browser, "192.168.1.10", "Alice 的房间", 1, 10, "Lobby", 1000L);
            Instance(browser, "PruneLan", 1000L + (long)(3f * 1000f) - 1);
            Assert.That(Visible(browser).Count, Is.EqualTo(1));
            Instance(browser, "PruneLan", 1000L + (long)(3f * 1000f) + 1);
            Assert.That(Visible(browser).Count, Is.Zero);
        }

        [Test]
        public void LanBrowserMarksFullAndInProgressRoomsUnavailable()
        {
            object browser = CreateBrowser("Lan");
            ApplyLan(browser, "192.168.1.10", "满员房间", 10, 10, "Lobby", 1000L);
            ApplyLan(browser, "192.168.1.11", "对局房间", 4, 10, "MatchInProgress", 1000L);
            IList visible = Visible(browser);
            Assert.That(visible.Count, Is.EqualTo(2));
            for (int i = 0; i < visible.Count; i++)
            {
                object entry = visible[i];
                Assert.That(Get(entry, "IsJoinable"), Is.False);
                if ((string)Get(entry, "RoomName") == "满员房间")
                {
                    Assert.That(Get(entry, "Availability").ToString(), Is.EqualTo("Full"));
                    Assert.That(Get(entry, "StatusText"), Is.EqualTo("已满"));
                }
                else
                {
                    Assert.That(Get(entry, "Availability").ToString(), Is.EqualTo("MatchInProgress"));
                    Assert.That(Get(entry, "StatusText"), Is.EqualTo("对局中"));
                }
            }
        }

        [Test]
        public void PublicBrowserShowsNothingUntilCompleteCodeQueried()
        {
            object browser = CreateBrowser("Public");
            Assert.That(Instance(browser, "GetPublicCodeState").ToString(), Is.EqualTo("Empty"));
            Assert.That(Visible(browser).Count, Is.Zero);

            Instance(browser, "SetFilter", "ABC");
            Assert.That(Instance(browser, "GetPublicCodeState").ToString(), Is.EqualTo("Incomplete"));
            Assert.That(Visible(browser).Count, Is.Zero);

            Instance(browser, "SetFilter", "0123456789AU");
            Assert.That(Instance(browser, "GetPublicCodeState").ToString(), Is.EqualTo("Invalid"));
            Assert.That(Visible(browser).Count, Is.Zero);

            Instance(browser, "SetFilter", "Alice");
            Assert.That(Visible(browser).Count, Is.Zero);

            IPAddress address = IPAddress.Parse("203.0.113.8");
            string code = (string)Static("RoomCodeCodec", "EncodeCompact", address, (ushort)27777);
            Instance(browser, "SetFilter", code);
            Assert.That(Instance(browser, "GetPublicCodeState").ToString(), Is.EqualTo("Ready"));
            Assert.That(Visible(browser).Count, Is.Zero);

            object[] queryArgs = { null, null, (ushort)0 };
            Assert.That(Instance(browser, "TryBeginPublicQuery", queryArgs), Is.True);
            Assert.That(queryArgs[0], Is.EqualTo(code));
            Assert.That(queryArgs[1], Is.EqualTo(address));
            Assert.That(queryArgs[2], Is.EqualTo((ushort)27777));
            object[] repeatArgs = { null, null, (ushort)0 };
            Assert.That(Instance(browser, "TryBeginPublicQuery", repeatArgs), Is.False);

            object info = New("NetRoomInfoMessage", "公网房间", EnumValue("NetRoomPhase", "Lobby"), (byte)2, (byte)10);
            Instance(browser, "ApplyPublicQueryResult", queryArgs[0], info, queryArgs[1], queryArgs[2], 48);
            IList visible = Visible(browser);
            Assert.That(visible.Count, Is.EqualTo(1));
            Assert.That(Get(visible[0], "RoomName"), Is.EqualTo("公网房间"));
            Assert.That(Get(visible[0], "LatencyMs"), Is.EqualTo(48));
            Assert.That(Get(visible[0], "RoomCodeDisplay"), Is.EqualTo(Static("RoomCodeCodec", "FormatCompact", code)));

            string otherCode = (string)Static("RoomCodeCodec", "EncodeCompact", IPAddress.Parse("203.0.113.9"), (ushort)27777);
            Instance(browser, "SetFilter", otherCode);
            Assert.That(Visible(browser).Count, Is.Zero);
            Assert.That(Get(browser, "PublicEntry"), Is.Null);

            Instance(browser, "SetFilter", code);
            Assert.That(Visible(browser).Count, Is.Zero);
            Instance(browser, "RetryPublicQuery");
            object[] retryArgs = { null, null, (ushort)0 };
            Assert.That(Instance(browser, "TryBeginPublicQuery", retryArgs), Is.True);
            Assert.That(retryArgs[0], Is.EqualTo(code));
            Instance(browser, "ApplyPublicQueryResult", retryArgs[0], info, retryArgs[1], retryArgs[2], 30);
            Assert.That(Visible(browser).Count, Is.EqualTo(1));
            Instance(browser, "ClearPublicResult");
            Assert.That(Visible(browser).Count, Is.Zero);
        }

        [Test]
        public void PublicBrowserIgnoresLanBroadcasts()
        {
            object browser = CreateBrowser("Public");
            ApplyLan(browser, "192.168.1.10", "Alice 的房间", 1, 10, "Lobby", 1000L);
            Assert.That(Visible(browser).Count, Is.Zero);
            Assert.That(Get(browser, "LanEntryCount"), Is.Zero);
        }

        [Test]
        public void BrowserModeSwitchClearsOtherModeEntries()
        {
            object browser = CreateBrowser("Lan");
            object info = CreateBroadcast("192.168.1.10", "Alice 的房间", 1, 10, "Lobby");
            Instance(browser, "ApplyLanBroadcast", info, 1000L);
            Assert.That(Visible(browser).Count, Is.EqualTo(1));

            Instance(browser, "SetMode", EnumValue("RoomBrowserMode", "Public"));
            Assert.That(Visible(browser).Count, Is.Zero);
            Assert.That(Get(browser, "LanEntryCount"), Is.Zero);

            Instance(browser, "SetMode", EnumValue("RoomBrowserMode", "Lan"));
            Assert.That(Visible(browser).Count, Is.Zero);
            Instance(browser, "ApplyLanBroadcast", info, 1000L);
            Assert.That(Visible(browser).Count, Is.EqualTo(1));
        }

        [Test]
        public void LobbyWorldInputActionIsRegistered()
        {
            object lobbyWorld = EnumValue("GJInputAction", "LobbyWorld");
            Assert.That(Convert.ToInt32(lobbyWorld), Is.EqualTo(31));
            Type catalogType = RuntimeType("InputActionCatalogSO");
            UnityEngine.Object catalog = AssetDatabase.LoadAssetAtPath("Assets/SO/Input/InputActionCatalog.asset", catalogType);
            Assert.That(catalog, Is.Not.Null);
            object action = catalogType.GetMethod("Find").Invoke(catalog, new[] { lobbyWorld });
            Assert.That(action, Is.Not.Null);
            Assert.That(Get(action, "Type").ToString(), Is.EqualTo("Button"));
            Assert.That(Get(action, "ActivationMode").ToString(), Is.EqualTo("Press"));
            IList bindings = (IList)Get(action, "Bindings");
            Assert.That(bindings.Count, Is.EqualTo(1));
            Assert.That(Get(bindings[0], "Path"), Is.EqualTo("<Keyboard>/8"));
            IList errors = (IList)catalogType.GetMethod("GetValidationErrors").Invoke(catalog, null);
            Assert.That(errors.Count, Is.Zero);
        }

        [Test]
        public void RoomSyncMapsNetworkRosterToSessionParticipants()
        {
            IList participants = (IList)Static("NetworkRoomSync", "BuildParticipants", CreateRoster(), "p01");
            Assert.That(participants, Is.Not.Null);
            Assert.That(participants.Count, Is.EqualTo(2));
            Assert.That(Get(participants[0], "ParticipantId"), Is.EqualTo("host"));
            Assert.That(Get(participants[0], "DisplayName"), Is.EqualTo("房主"));
            Assert.That(Get(participants[0], "ModelId"), Is.EqualTo("character.anbi"));
            Assert.That(Get(participants[0], "IsLocalPlayer"), Is.EqualTo(false));
            Assert.That(Get(participants[1], "ParticipantId"), Is.EqualTo("p01"));
            Assert.That(Get(participants[1], "DisplayName"), Is.EqualTo("玩家0001"));
            Assert.That(Get(participants[1], "ModelId"), Is.EqualTo("character.belle"));
            Assert.That(Get(participants[1], "IsLocalPlayer"), Is.EqualTo(true));
        }

        [Test]
        public void RoomSyncSkipsEmptyEntriesAndNullRoster()
        {
            IList none = (IList)Static("NetworkRoomSync", "BuildParticipants", (object)null, "p01");
            Assert.That(none, Is.Not.Null);
            Assert.That(none.Count, Is.Zero);
            Type entryType = RuntimeType("NetParticipantEntry");
            Array roster = Array.CreateInstance(entryType, 2);
            roster.SetValue(New("NetParticipantEntry", "", "空标识", "character.anbi", false, (ushort)0), 0);
            roster.SetValue(null, 1);
            IList result = (IList)Static("NetworkRoomSync", "BuildParticipants", roster, "");
            Assert.That(result.Count, Is.Zero);
        }

        [Test]
        public void LobbyPositionMessagesRoundTrip()
        {
            byte[] single = (byte[])Static("NetProtocol", "EncodeLobbyPosition",
                new Vector3(1.5f, 2.25f, -3.5f), (ushort)1234);
            object[] singleArgs = { single, 0, single.Length, Vector3.zero, (ushort)0 };
            Assert.That(Static("NetProtocol", "TryDecodeLobbyPosition", singleArgs), Is.True);
            Assert.That((Vector3)singleArgs[3], Is.EqualTo(new Vector3(1.5f, 2.25f, -3.5f)));
            Assert.That(singleArgs[4], Is.EqualTo((ushort)1234));

            ushort wrappedYaw = (ushort)Static("NetProtocol", "QuantizeYaw", -90f);
            float yawDegrees = (float)Static("NetProtocol", "DequantizeYaw", wrappedYaw);
            Assert.That(yawDegrees, Is.EqualTo(270f).Within(0.05f));
            Assert.That(Static("NetProtocol", "QuantizeYaw", 360f), Is.EqualTo((ushort)0));

            Type lobbyPosType = RuntimeType("NetLobbyPosition");
            IList positions = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(lobbyPosType));
            positions.Add(New("NetLobbyPosition", "host", new Vector3(1f, 0f, 2f), (ushort)100));
            positions.Add(New("NetLobbyPosition", "p01", new Vector3(-4f, 0f, 5f), (ushort)200));
            byte[] batch = (byte[])Static("NetProtocol", "EncodeLobbyPosBatch", positions);
            object[] batchArgs = { batch, 0, batch.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeLobbyPosBatch", batchArgs), Is.True);
            IList decoded = (IList)batchArgs[3];
            Assert.That(decoded.Count, Is.EqualTo(2));
            Assert.That(Get(decoded[0], "ParticipantId"), Is.EqualTo("host"));
            Assert.That((Vector3)Get(decoded[0], "Position"), Is.EqualTo(new Vector3(1f, 0f, 2f)));
            Assert.That(Get(decoded[1], "ParticipantId"), Is.EqualTo("p01"));
            Assert.That((Vector3)Get(decoded[1], "Position"), Is.EqualTo(new Vector3(-4f, 0f, 5f)));
            Assert.That(Get(decoded[1], "Yaw"), Is.EqualTo((ushort)200));
        }

        [Test]
        public void AppearanceUpdateRoundTripsAndLimits()
        {
            byte[] payload = (byte[])Static("NetProtocol", "EncodeAppearanceUpdate", "character.belle");
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeAppearanceUpdate", args), Is.True);
            Assert.That(args[3], Is.EqualTo("character.belle"));

            byte[] longPayload = (byte[])Static("NetProtocol", "EncodeAppearanceUpdate", new string('a', 200));
            object[] longArgs = { longPayload, 0, longPayload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeAppearanceUpdate", longArgs), Is.True);
            Assert.That(((string)longArgs[3]).Length, Is.EqualTo(64));
            Assert.That(Static("NetworkRoomHost", "IsAllowedModelId", "character.belle"), Is.True);
            Assert.That(Static("NetworkRoomHost", "IsAllowedModelId", "character.unknown"), Is.False);
        }

        [Test]
        public void PreparationChatAndSignalMessagesRoundTrip()
        {
            object prep = New("NetPreparationStateMessage", true, 4.5f, (byte)3, (byte)5, true, "炼油厂");
            byte[] prepBytes = (byte[])Static("NetProtocol", "EncodePreparationState", prep);
            object[] prepArgs = { prepBytes, 0, prepBytes.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodePreparationState", prepArgs), Is.True);
            object decodedPrep = prepArgs[3];
            Assert.That(Get(decodedPrep, "Active"), Is.EqualTo(true));
            Assert.That((float)Get(decodedPrep, "Remaining"), Is.EqualTo(4.5f).Within(0.001f));
            Assert.That(Get(decodedPrep, "Inside"), Is.EqualTo((byte)3));
            Assert.That(Get(decodedPrep, "Total"), Is.EqualTo((byte)5));
            Assert.That(Get(decodedPrep, "Majority"), Is.EqualTo(true));
            Assert.That(Get(decodedPrep, "Destination"), Is.EqualTo("炼油厂"));

            byte[] chatSend = (byte[])Static("NetProtocol", "EncodeChatSend", "  大家好  ");
            object[] chatSendArgs = { chatSend, 0, chatSend.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeChatSend", chatSendArgs), Is.True);
            Assert.That(chatSendArgs[3], Is.EqualTo("大家好"));

            byte[] longSend = (byte[])Static("NetProtocol", "EncodeChatSend", new string('字', 300));
            object[] longArgs = { longSend, 0, longSend.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeChatSend", longArgs), Is.True);
            Assert.That(((string)longArgs[3]).Length, Is.EqualTo(200));

            object chat = New("NetChatMessage", "p01", "玩家0001", "集合", (byte)0, 2, 12.5f);
            byte[] chatBytes = (byte[])Static("NetProtocol", "EncodeChatMessage", chat);
            object[] chatArgs = { chatBytes, 0, chatBytes.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeChatMessage", chatArgs), Is.True);
            object decodedChat = chatArgs[3];
            Assert.That(Get(decodedChat, "SenderId"), Is.EqualTo("p01"));
            Assert.That(Get(decodedChat, "SenderName"), Is.EqualTo("玩家0001"));
            Assert.That(Get(decodedChat, "Text"), Is.EqualTo("集合"));
            Assert.That(Get(decodedChat, "Channel"), Is.EqualTo((byte)0));
            Assert.That(Get(decodedChat, "Team"), Is.EqualTo(2));
            Assert.That((float)Get(decodedChat, "Time"), Is.EqualTo(12.5f).Within(0.001f));

            byte[] signal = (byte[])Static("NetProtocol", "EncodeSignal", (byte)3, new Vector3(1f, 2f, 3f));
            object[] signalArgs = { signal, 0, signal.Length, (byte)0, Vector3.zero };
            Assert.That(Static("NetProtocol", "TryDecodeSignal", signalArgs), Is.True);
            Assert.That(signalArgs[3], Is.EqualTo((byte)3));
            Assert.That((Vector3)signalArgs[4], Is.EqualTo(new Vector3(1f, 2f, 3f)));
        }

        [Test]
        public void TacticalSignalMessagesRoundTrip()
        {
            object request = New("NetTacticalSignalRequest", "enemy",
                new Vector3(1f, 1.5f, 2f), new Vector3(0f, 0f, 1f),
                new Vector3(4f, 1.2f, 9f), (byte)1, (byte)3,
                "character.anbi", "weapon.ak", true);
            byte[] requestBytes = (byte[])Static("NetProtocol", "EncodeTacticalSignalRequest", request);
            object[] requestArgs = { requestBytes, 0, requestBytes.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeTacticalSignalRequest", requestArgs), Is.True);
            object decodedRequest = requestArgs[3];
            Assert.That(Get(decodedRequest, "SignalId"), Is.EqualTo("enemy"));
            Assert.That((Vector3)Get(decodedRequest, "Position"), Is.EqualTo(new Vector3(4f, 1.2f, 9f)));
            Assert.That(Get(decodedRequest, "TargetKind"), Is.EqualTo((byte)1));
            Assert.That(Get(decodedRequest, "TargetSlot"), Is.EqualTo((byte)3));
            Assert.That(Get(decodedRequest, "EnemyModelId"), Is.EqualTo("character.anbi"));
            Assert.That(Get(decodedRequest, "WeaponResourceId"), Is.EqualTo("weapon.ak"));
            Assert.That(Get(decodedRequest, "Recognized"), Is.EqualTo(true));

            object[] badRequestArgs = { requestBytes, 0, 12, null };
            Assert.That(Static("NetProtocol", "TryDecodeTacticalSignalRequest", badRequestArgs), Is.False);

            object message = New("NetTacticalSignalMessage", 42L, (byte)3, "p03", "玩家0003",
                1, (byte)2, "enemy", new Vector3(5f, 1f, 6f), new Color(0.2f, 0.4f, 0.6f, 1f),
                6.5f, "ui.signal.enemy", "character.belle", "weapon.ak", "[玩家0003]发现敌人",
                "发现敌人", "voice.anbi.enemy", (byte)1, (byte)7,
                new Vector3(0.1f, 0.2f, 0.3f), true);
            byte[] messageBytes = (byte[])Static("NetProtocol", "EncodeTacticalSignal", message);
            object[] messageArgs = { messageBytes, 0, messageBytes.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeTacticalSignal", messageArgs), Is.True);
            object decoded = messageArgs[3];
            Assert.That(Get(decoded, "Sequence"), Is.EqualTo(42L));
            Assert.That(Get(decoded, "SenderSlot"), Is.EqualTo((byte)3));
            Assert.That(Get(decoded, "SenderId"), Is.EqualTo("p03"));
            Assert.That(Get(decoded, "SenderTeam"), Is.EqualTo(1));
            Assert.That(Get(decoded, "RoundIndex"), Is.EqualTo((byte)2));
            Assert.That(Get(decoded, "SignalId"), Is.EqualTo("enemy"));
            Assert.That((Vector3)Get(decoded, "Position"), Is.EqualTo(new Vector3(5f, 1f, 6f)));
            Assert.That((Color)Get(decoded, "Color"), Is.EqualTo(new Color(0.2f, 0.4f, 0.6f, 1f)));
            Assert.That((float)Get(decoded, "Duration"), Is.EqualTo(6.5f).Within(0.001f));
            Assert.That(Get(decoded, "IconResourceId"), Is.EqualTo("ui.signal.enemy"));
            Assert.That(Get(decoded, "EnemyModelId"), Is.EqualTo("character.belle"));
            Assert.That(Get(decoded, "WeaponResourceId"), Is.EqualTo("weapon.ak"));
            Assert.That(Get(decoded, "Notice"), Is.EqualTo("[玩家0003]发现敌人"));
            Assert.That(Get(decoded, "VoiceText"), Is.EqualTo("发现敌人"));
            Assert.That(Get(decoded, "VoiceAudioResourceId"), Is.EqualTo("voice.anbi.enemy"));
            Assert.That(Get(decoded, "TargetKind"), Is.EqualTo((byte)1));
            Assert.That(Get(decoded, "TargetSlot"), Is.EqualTo((byte)7));
            Assert.That((Vector3)Get(decoded, "FollowLocalPosition"),
                Is.EqualTo(new Vector3(0.1f, 0.2f, 0.3f)));
            Assert.That(Get(decoded, "Recognized"), Is.EqualTo(true));

            object[] badMessageArgs = { messageBytes, 0, 20, null };
            Assert.That(Static("NetProtocol", "TryDecodeTacticalSignal", badMessageArgs), Is.False);
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }

        private static object New(string typeName, params object[] args)
        {
            return Activator.CreateInstance(RuntimeType(typeName), args);
        }

        private static object EnumValue(string typeName, string member)
        {
            return Enum.Parse(RuntimeType(typeName), member);
        }

        private static object Static(string typeName, string methodName, params object[] args)
        {
            return FindMethod(RuntimeType(typeName), methodName, args.Length, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);
        }

        private static object Instance(object target, string methodName, params object[] args)
        {
            return FindMethod(target.GetType(), methodName, args.Length, BindingFlags.Public | BindingFlags.Instance).Invoke(target, args);
        }

        private static MethodInfo FindMethod(Type type, string methodName, int parameterCount, BindingFlags flags)
        {
            MethodInfo[] methods = type.GetMethods(flags);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == methodName && methods[i].GetParameters().Length == parameterCount)
                {
                    return methods[i];
                }
            }
            Assert.Fail("未找到方法：" + type.Name + "." + methodName + "/" + parameterCount);
            return null;
        }

        private static object Get(object target, string propertyName)
        {
            PropertyInfo property = target.GetType().GetProperty(propertyName);
            Assert.That(property, Is.Not.Null, propertyName);
            return property.GetValue(target);
        }

        private static object CreateBrowser(string mode)
        {
            return New("RoomBrowser", EnumValue("RoomBrowserMode", mode));
        }

        private static IList Visible(object browser)
        {
            return (IList)Get(browser, "VisibleEntries");
        }

        private static object CreateBroadcast(
            string addressText,
            string roomName,
            byte playerCount,
            byte maxPlayers,
            string phase)
        {
            IPAddress address = IPAddress.Parse(addressText);
            byte[] payload = (byte[])Static("RoomCodeCodec", "EncodePayload", address, (ushort)27777);
            string code = (string)Static("RoomCodeCodec", "EncodeCompactFromPayload", payload, 0);
            return New("LanRoomBroadcastInfo", payload, code, roomName, EnumValue("NetRoomPhase", phase), playerCount, maxPlayers);
        }

        private static void ApplyLan(
            object browser,
            string addressText,
            string roomName,
            byte playerCount,
            byte maxPlayers,
            string phase,
            long nowMs)
        {
            Instance(browser, "ApplyLanBroadcast", CreateBroadcast(addressText, roomName, playerCount, maxPlayers, phase), nowMs);
        }

        private static bool TryDecodeBroadcast(byte[] data)
        {
            object[] args = { data, data.Length, null };
            return (bool)Static("LanRoomBroadcastCodec", "TryDecode", args);
        }

        private static bool TryParseUdp(byte[] data, int length)
        {
            object[] args = { data, length, Activator.CreateInstance(RuntimeType("NetUdpPacket")) };
            return (bool)Static("NetProtocol", "TryParseUdpPacket", args);
        }

        private static Array CreateRoster()
        {
            Type entryType = RuntimeType("NetParticipantEntry");
            Array roster = Array.CreateInstance(entryType, 2);
            roster.SetValue(New("NetParticipantEntry", "host", "房主", "character.anbi", true, (ushort)0), 0);
            roster.SetValue(New("NetParticipantEntry", "p01", "玩家0001", "character.belle", false, (ushort)34), 1);
            return roster;
        }

        [Test]
        public void ChatSubmitInterceptorDefersLocalPublish()
        {
            Type channelType = RuntimeType("ChatChannel");
            Type funcType = typeof(Func<,,,,,,>).MakeGenericType(
                typeof(string), typeof(string), typeof(string), typeof(string),
                channelType, typeof(int), typeof(bool));
            ParameterExpression[] parameters = new ParameterExpression[6];
            for (int i = 0; i < 4; i++)
            {
                parameters[i] = Expression.Parameter(typeof(string));
            }
            parameters[4] = Expression.Parameter(channelType);
            parameters[5] = Expression.Parameter(typeof(int));
            Delegate interceptor = Expression.Lambda(funcType, Expression.Constant(true), parameters).Compile();
            FieldInfo field = RuntimeType("LocalChatService").GetField("SubmitInterceptor");
            Assert.That(field, Is.Not.Null);
            field.SetValue(null, interceptor);
            try
            {
                Static("LocalChatService", "Clear", "Lobby");
                Static("LocalChatService", "SubmitLocal", "Lobby", "p01", "玩家0001", "你好",
                    EnumValue("ChatChannel", "Global"), -1);
                IList records = (IList)Static("LocalChatService", "GetRecords", "Lobby");
                Assert.That(records.Count, Is.EqualTo(0));
            }
            finally
            {
                field.SetValue(null, null);
                Static("LocalChatService", "Clear", "Lobby");
            }
        }

        [Test]
        public void SignalInterceptorDefersNotice()
        {
            Type funcType = typeof(Func<,,,>).MakeGenericType(
                typeof(string), typeof(string), typeof(int), typeof(bool));
            ParameterExpression[] parameters =
            {
                Expression.Parameter(typeof(string)),
                Expression.Parameter(typeof(string)),
                Expression.Parameter(typeof(int))
            };
            Delegate interceptor = Expression.Lambda(funcType,
                Expression.Constant(true), parameters).Compile();
            FieldInfo field = RuntimeType("LocalChatService").GetField("SignalInterceptor");
            Assert.That(field, Is.Not.Null);
            field.SetValue(null, interceptor);
            try
            {
                Static("LocalChatService", "Clear", "Lobby");
                Static("LocalChatService", "PublishSignalNotice", "Lobby", "前方发现敌人", -1);
                IList records = (IList)Static("LocalChatService", "GetRecords", "Lobby");
                Assert.That(records.Count, Is.EqualTo(0));
            }
            finally
            {
                field.SetValue(null, null);
                Static("LocalChatService", "Clear", "Lobby");
            }
        }

        [Test]
        public void AppearanceReportRequiresOnlineRoom()
        {
            Assert.That(Static("NetworkAppearanceSync", "Report", "character.anbi"),
                Is.EqualTo(false));
            Assert.That(Static("NetworkAppearanceSync", "Report", "unknown.model"),
                Is.EqualTo(false));
        }

        [Test]
        public void ChatRelayEntryMappingRoundTrips()
        {
            object message = New("NetChatMessage", "p01", "玩家0001", "集合",
                (byte)1, 2, 12.5f);
            object entry = Static("NetworkChatRelay", "ToEntry", message);
            Type entryType = entry.GetType();
            Assert.That(entryType.GetField("SenderId").GetValue(entry), Is.EqualTo("p01"));
            Assert.That(entryType.GetField("SenderName").GetValue(entry), Is.EqualTo("玩家0001"));
            Assert.That(entryType.GetField("Text").GetValue(entry), Is.EqualTo("集合"));
            Assert.That(entryType.GetField("Channel").GetValue(entry).ToString(), Is.EqualTo("Team"));
            Assert.That(entryType.GetField("Team").GetValue(entry), Is.EqualTo(2));
            object restored = Static("NetworkChatRelay", "FromEntry", entry);
            Assert.That(Get(restored, "SenderId"), Is.EqualTo("p01"));
            Assert.That(Get(restored, "Text"), Is.EqualTo("集合"));
            Assert.That(Get(restored, "Channel"), Is.EqualTo((byte)1));
            Assert.That(Get(restored, "Team"), Is.EqualTo(2));
        }

        [Test]
        public void MatchStartMessageRoundTripsSlots()
        {
            Type slotType = RuntimeType("NetMatchSlot");
            Array slots = Array.CreateInstance(slotType, 2);
            slots.SetValue(New("NetMatchSlot", 0, 1, "房主", "character.anbi",
                "p.host", string.Empty, false, true, (byte)0), 0);
            slots.SetValue(New("NetMatchSlot", 1, 0, "玩家0001", "character.belle",
                "p01", string.Empty, false, false, (byte)1), 1);
            object message = New("NetMatchStartMessage", "solo", "battlefield1",
                "BattleField1", slots);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeMatchStart", message);
            Assert.That(payload, Is.Not.Null);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeMatchStart", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "ModeId"), Is.EqualTo("solo"));
            Assert.That(Get(decoded, "MapId"), Is.EqualTo("battlefield1"));
            Assert.That(Get(decoded, "SceneName"), Is.EqualTo("BattleField1"));
            System.Collections.IList restored = (System.Collections.IList)Get(decoded, "Slots");
            Assert.That(restored.Count, Is.EqualTo(2));
            Assert.That(Get(restored[0], "ParticipantId"), Is.EqualTo("p.host"));
            Assert.That(Get(restored[0], "IsLocalPlayer"), Is.EqualTo(true));
            Assert.That(Get(restored[1], "Difficulty"), Is.EqualTo((byte)1));
        }

        [Test]
        public void MirrorRulesNeverFinishRound()
        {
            object rules = New("NetworkMirrorRules");
            Assert.That(Get(rules, "HasTimeLimit"), Is.EqualTo(false));
            Assert.That(Get(rules, "RemainingTime"), Is.EqualTo(0f));
            object[] args = { -1 };
            Assert.That(Instance(rules, "IsRoundFinished", args), Is.False);
            Assert.That(args[0], Is.EqualTo(-1));
        }

        [Test]
        public void PreparationMajorityAcceptsExactlyHalf()
        {
            Assert.That(Static("MatchPreparationCtrl", "IsMajorityReached", 5, 10), Is.True);
            Assert.That(Static("MatchPreparationCtrl", "IsMajorityReached", 4, 10), Is.False);
            Assert.That(Static("MatchPreparationCtrl", "IsMajorityReached", 1, 1), Is.True);
            Assert.That(Static("MatchPreparationCtrl", "IsMajorityReached", 0, 0), Is.False);
        }

        [Test]
        public void PreparationZoneDefaultsToLocalLaunch()
        {
            GameObject zoneObject = new GameObject("准备区", typeof(BoxCollider));
            Component zone = zoneObject.AddComponent(RuntimeType("MatchPreparationCtrl"));
            Assert.That(Get(zone, "LaunchOnComplete"), Is.EqualTo(true));
            Assert.That(Get(zone, "DestinationName"), Is.EqualTo(string.Empty));
            Assert.That(Get(zone, "IsPreparing"), Is.EqualTo(false));
            UnityEngine.Object.DestroyImmediate(zoneObject);
        }

        [Test]
        public void NetworkUiFactoryBuildsOverlayCanvas()
        {
            Canvas canvas = (Canvas)Static("NetworkUiFactory", "CreateOverlayCanvas", "测试界面", 70);
            Assert.That(canvas, Is.Not.Null);
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(canvas.sortingOrder, Is.EqualTo(70));
            UnityEngine.Object.DestroyImmediate(canvas.gameObject);
        }

        [Test]
        public void ConfirmDialogCreatesOverlayRoot()
        {
            object dialog = Static("NetworkConfirmDialog", "Show",
                "踢出玩家", "确认将玩家移出房间？", "确认", "取消", null, null);
            Component component = dialog as Component;
            Assert.That(component, Is.Not.Null);
            Assert.That(component.GetComponent<Canvas>(), Is.Not.Null);
            UnityEngine.Object.DestroyImmediate(component.gameObject);
        }

        [Test]
        public void RoomRowBindsNameAndLatency()
        {
            GameObject rowObject = new GameObject("名册行");
            Component row = rowObject.AddComponent(RuntimeType("NetworkRoomRow"));
            Instance(row, "Configure");
            Instance(row, "Bind", "p01", "玩家0001", false, false, (ushort)34, null);
            FieldInfo nameField = row.GetType().GetField("_nameText",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo latencyField = row.GetType().GetField("_latencyText",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(nameField, Is.Not.Null);
            Assert.That(latencyField, Is.Not.Null);
            Assert.That(Get(nameField.GetValue(row), "text").ToString(), Does.Contain("玩家0001"));
            Assert.That(Get(latencyField.GetValue(row), "text"), Is.EqualTo("34 ms"));
            UnityEngine.Object.DestroyImmediate(rowObject);
        }

        [Test]
        public void InputBatchRoundTripsAndRejectsInvalidPhase()
        {
            Type commandType = RuntimeType("NetInputCommand");
            Array commands = Array.CreateInstance(commandType, 2);
            commands.SetValue(New("NetInputCommand", (byte)0, (byte)1,
                new Vector2(0.5f, -0.25f)), 0);
            commands.SetValue(New("NetInputCommand", (byte)4, (byte)0, Vector2.zero), 1);
            object batch = New("NetInputBatchMessage", (uint)17, (byte)3, commands);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeInputBatch", batch);
            Assert.That(payload, Is.Not.Null);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeInputBatch", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "Sequence"), Is.EqualTo((uint)17));
            Assert.That(Get(decoded, "Slot"), Is.EqualTo((byte)3));
            System.Collections.IList restored =
                (System.Collections.IList)Get(decoded, "Commands");
            Assert.That(restored.Count, Is.EqualTo(2));
            Assert.That(Get(restored[0], "Action"), Is.EqualTo((byte)0));
            Assert.That(Get(restored[0], "Value"), Is.EqualTo(new Vector2(0.5f, -0.25f)));
            byte[] tampered = (byte[])payload.Clone();
            tampered[7] = 3;
            object[] bad = { tampered, 0, tampered.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeInputBatch", bad), Is.False);
        }

        [Test]
        public void SnapshotMessageRoundTripsTeamsAndEntities()
        {
            Type teamType = RuntimeType("NetTeamSnapshot");
            Array teams = Array.CreateInstance(teamType, 2);
            teams.SetValue(New("NetTeamSnapshot", (byte)0, 7, 2), 0);
            teams.SetValue(New("NetTeamSnapshot", (byte)1, 4, 1), 1);
            Type entityType = RuntimeType("NetEntitySnapshot");
            Array entities = Array.CreateInstance(entityType, 2);
            entities.SetValue(New("NetEntitySnapshot", (byte)0, new Vector3(1f, 2f, 3f),
                (ushort)32768, (ushort)100, (byte)1, 3, 1, 2, 300), 0);
            entities.SetValue(New("NetEntitySnapshot", (byte)1, new Vector3(-4f, 0f, 8f),
                (ushort)0, (ushort)0, (byte)0, 0, 4, 0, 10), 1);
            object message = New("NetSnapshotMessage", (uint)99, (byte)2,
                (byte)3, 42.5f, teams, entities);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeSnapshot", message);
            Assert.That(payload, Is.Not.Null);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeSnapshot", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "Sequence"), Is.EqualTo((uint)99));
            Assert.That(Get(decoded, "RoundTimeRemaining"), Is.EqualTo(42.5f));
            System.Collections.IList restoredTeams =
                (System.Collections.IList)Get(decoded, "Teams");
            Assert.That(restoredTeams.Count, Is.EqualTo(2));
            Assert.That(Get(restoredTeams[0], "Score"), Is.EqualTo(7));
            System.Collections.IList restoredEntities =
                (System.Collections.IList)Get(decoded, "Entities");
            Assert.That(restoredEntities.Count, Is.EqualTo(2));
            Assert.That(Get(restoredEntities[0], "Slot"), Is.EqualTo((byte)0));
            Assert.That(Get(restoredEntities[0], "Position"), Is.EqualTo(new Vector3(1f, 2f, 3f)));
            Assert.That(Get(restoredEntities[1], "Health"), Is.EqualTo((ushort)0));
        }

        [Test]
        public void HostActionWhitelistRejectsLocalOnlyActions()
        {
            Assert.That(Static("NetworkMatchHost", "IsAllowedAction",
                Convert.ToByte(EnumValue("GJInputAction", "Move"))), Is.True);
            Assert.That(Static("NetworkMatchHost", "IsAllowedAction",
                Convert.ToByte(EnumValue("GJInputAction", "Fire"))), Is.True);
            Assert.That(Static("NetworkMatchHost", "IsAllowedAction",
                Convert.ToByte(EnumValue("GJInputAction", "Scoreboard"))), Is.False);
            Assert.That(Static("NetworkMatchHost", "IsAllowedAction", (byte)250), Is.False);
        }

        [Test]
        public void MatchResultRoundTripsWeaponStatistics()
        {
            Type reasonType = RuntimeType("NetWeaponKillReasonCount");
            Array reasons = Array.CreateInstance(reasonType, 1);
            reasons.SetValue(New("NetWeaponKillReasonCount", 1, 3), 0);
            Type weaponType = RuntimeType("NetWeaponStat");
            Array weapons = Array.CreateInstance(weaponType, 1);
            weapons.SetValue(New("NetWeaponStat", "weapon.ak47.data", "AK47",
                "ui.weapon.ak47", (byte)0, 5, 500, 2, 1, reasons), 0);
            Type resultType = RuntimeType("NetParticipantResult");
            Array results = Array.CreateInstance(resultType, 1);
            results.SetValue(New("NetParticipantResult", (byte)2, "p01", "玩家0001",
                "character.anbi", string.Empty, 7, 3, 4, 2, 1, 700, weapons), 0);
            Type teamType = RuntimeType("NetTeamSnapshot");
            Array teams = Array.CreateInstance(teamType, 1);
            teams.SetValue(New("NetTeamSnapshot", (byte)0, 30, 2), 0);
            object message = New("NetMatchResultMessage", 1, (byte)3, 2,
                30, 12, teams, results);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeMatchResult", message);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeMatchResult", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "WinningTeam"), Is.EqualTo(1));
            Assert.That(Get(decoded, "HighlightSlot"), Is.EqualTo(2));
            System.Collections.IList restored =
                (System.Collections.IList)Get(decoded, "Results");
            Assert.That(restored.Count, Is.EqualTo(1));
            Assert.That(Get(restored[0], "PlayerName"), Is.EqualTo("玩家0001"));
            System.Collections.IList restoredWeapons =
                (System.Collections.IList)Get(restored[0], "Weapons");
            Assert.That(restoredWeapons.Count, Is.EqualTo(1));
            Assert.That(Get(restoredWeapons[0], "WeaponId"), Is.EqualTo("weapon.ak47.data"));
            object converted = Static("NetworkMatchResult", "ConvertWeapons",
                Get(restored[0], "Weapons"));
            System.Collections.IList stats = (System.Collections.IList)converted;
            Assert.That(stats.Count, Is.EqualTo(1));
            Assert.That(stats[0].GetType().GetField("Kills").GetValue(stats[0]),
                Is.EqualTo(5));
        }

        [Test]
        public void KillEventAndReplayChunkRoundTrip()
        {
            object kill = New("NetKillEventMessage", (byte)1, (byte)3,
                "weapon.ak47.data", "AK47", true, (byte)0, 2);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeKillEvent", kill);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeKillEvent", args), Is.True);
            Assert.That(Get(args[3], "VictimSlot"), Is.EqualTo((byte)3));
            Assert.That(Get(args[3], "WasHeadshot"), Is.EqualTo(true));
            byte[] data = new byte[] { 1, 2, 3, 4, 5 };
            byte[] chunk = (byte[])Static("NetProtocol", "EncodeReplayChunk",
                (byte)1, (uint)2, (uint)10, data, 0, 5);
            object[] chunkArgs = { chunk, 0, chunk.Length, (byte)0, (uint)0,
                (uint)0, null };
            Assert.That(Static("NetProtocol", "TryDecodeReplayChunk", chunkArgs), Is.True);
            Assert.That(chunkArgs[3], Is.EqualTo((byte)1));
            Assert.That(chunkArgs[4], Is.EqualTo((uint)2));
            Assert.That(chunkArgs[5], Is.EqualTo((uint)10));
            Assert.That((byte[])chunkArgs[6], Is.EqualTo(data));
            byte[] complete = (byte[])Static("NetProtocol", "EncodeReplayComplete", (byte)1);
            object[] completeArgs = { complete, 0, complete.Length, (byte)0 };
            Assert.That(Static("NetProtocol", "TryDecodeReplayComplete", completeArgs), Is.True);
            Assert.That(completeArgs[3], Is.EqualTo((byte)1));
        }

        [Test]
        public void PossessionMessagesRoundTrip()
        {
            byte[] request = (byte[])Static("NetProtocol", "EncodePossessRequest", (byte)7);
            object[] requestArgs = { request, 0, request.Length, (byte)0 };
            Assert.That(Static("NetProtocol", "TryDecodePossessRequest", requestArgs), Is.True);
            Assert.That(requestArgs[3], Is.EqualTo((byte)7));
            byte[] result = (byte[])Static("NetProtocol", "EncodePossessionResult",
                true, (byte)4);
            object[] resultArgs = { result, 0, result.Length, false, (byte)0 };
            Assert.That(Static("NetProtocol", "TryDecodePossessionResult", resultArgs), Is.True);
            Assert.That(resultArgs[3], Is.EqualTo(true));
            Assert.That(resultArgs[4], Is.EqualTo((byte)4));
            byte[] denied = (byte[])Static("NetProtocol", "EncodePossessionResult",
                false, (byte)9);
            object[] deniedArgs = { denied, 0, denied.Length, true, (byte)0 };
            Assert.That(Static("NetProtocol", "TryDecodePossessionResult", deniedArgs), Is.True);
            Assert.That(deniedArgs[3], Is.EqualTo(false));
        }

        [Test]
        public void ChatRelayResolvesMatchContext()
        {
            Assert.That(Static("NetworkChatRelay", "ResolveContext",
                EnumValue("NetworkState", "Lobby")), Is.EqualTo("Lobby"));
            Assert.That(Static("NetworkChatRelay", "ResolveContext",
                EnumValue("NetworkState", "InMatch")), Is.EqualTo("Match"));
            Assert.That((string)RuntimeType("NetworkChatRelay").GetField("MatchContext",
                BindingFlags.Public | BindingFlags.Static).GetValue(null), Is.EqualTo("Match"));
        }

        [Test]
        public void DiagnosticsPingRoundTrip()
        {
            byte[] payload = (byte[])Static("NetProtocol", "EncodePing", (uint)123456);
            object[] args = { payload, 0, payload.Length, (uint)0 };
            Assert.That(Static("NetProtocol", "TryDecodePing", args), Is.True);
            Assert.That(args[3], Is.EqualTo((uint)123456));
            object[] shortArgs = { new byte[2], 0, 2, (uint)0 };
            Assert.That(Static("NetProtocol", "TryDecodePing", shortArgs), Is.False);
        }

        [Test]
        public void BombStateRoundTripsMoneyAndView()
        {
            Type moneyType = RuntimeType("NetBombMoney");
            Array money = Array.CreateInstance(moneyType, 2);
            money.SetValue(New("NetBombMoney", (byte)0, 800), 0);
            money.SetValue(New("NetBombMoney", (byte)1, 3250), 1);
            object message = New("NetBombStateMessage", (byte)2, (byte)255,
                (byte)1, new Vector3(3f, 1f, -2f), 18.5f, 0.4f,
                (byte)1, (byte)3, 0, 1, 4.5f, true, (byte)2, money);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeBombState", message);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeBombState", args), Is.True);
            object decoded = args[3];
            Assert.That(Get(decoded, "State"), Is.EqualTo((byte)2));
            Assert.That(Get(decoded, "FuseRemaining"), Is.EqualTo(18.5f));
            Assert.That(Get(decoded, "InteractionSlot"), Is.EqualTo((byte)3));
            System.Collections.IList restored =
                (System.Collections.IList)Get(decoded, "Money");
            Assert.That(restored.Count, Is.EqualTo(2));
            Assert.That(Get(restored[1], "Money"), Is.EqualTo(3250));
            Static("NetworkBombView", "Apply", decoded);
            object[] viewArgs = { 1, 0 };
            Assert.That(Static("NetworkBombView", "TryGetMoney", viewArgs), Is.True);
            Assert.That(viewArgs[1], Is.EqualTo(3250));
            Assert.That(RuntimeType("NetworkBombView").GetProperty("IsActive")
                .GetValue(null), Is.True);
            Static("NetworkBombView", "Clear");
        }

        [Test]
        public void RoomLifecycleUsesLobbySceneConstants()
        {
            Assert.That((string)RuntimeType("NetworkRoomLifecycle").GetField("LobbySceneName",
                BindingFlags.NonPublic | BindingFlags.Static).GetValue(null), Is.EqualTo("Lobby"));
            Assert.That((string)RuntimeType("NetworkChatRelay").GetField("LobbyContext",
                BindingFlags.Public | BindingFlags.Static).GetValue(null), Is.EqualTo("Lobby"));
        }

        [Test]
        public void RoomListPanelUsesConfiguredRefreshInterval()
        {
            Assert.That(RuntimeType("RoomListPanel").GetField("_nextRefresh",
                BindingFlags.NonPublic | BindingFlags.Instance), Is.Not.Null);
            Assert.That((float)RuntimeType("NetConstants").GetField(
                "RoomListRefreshInterval",
                BindingFlags.Public | BindingFlags.Static).GetValue(null),
                Is.EqualTo(2f));
        }

        [Test]
        public void ReconnectAndDebugLoggingContracts()
        {
            Type service = RuntimeType("NetworkReconnectService");
            Assert.That(service.GetProperty("LastRoomCode"), Is.Not.Null);
            Assert.That(service.GetProperty("HasRecentRoom"), Is.Not.Null);
            Assert.That(service.GetField("MaxAttempts",
                BindingFlags.NonPublic | BindingFlags.Static), Is.Not.Null);
            Assert.That(RuntimeType("NetDebug").GetField("Enabled",
                BindingFlags.Public | BindingFlags.Static), Is.Not.Null);
            Assert.That(RuntimeType("NetworkMgr").GetProperty("DebugLogging"),
                Is.Not.Null);
        }

        [Test]
        public void SnapshotCarriesFullFlag()
        {
            Type teamType = RuntimeType("NetTeamSnapshot");
            Array teams = Array.CreateInstance(teamType, 1);
            teams.SetValue(New("NetTeamSnapshot", (byte)0, 1, 0), 0);
            Type entityType = RuntimeType("NetEntitySnapshot");
            Array entities = Array.CreateInstance(entityType, 1);
            entities.SetValue(New("NetEntitySnapshot", (byte)0, Vector3.zero,
                (ushort)0, (ushort)100, (byte)1, 0, 0, 0, 0), 0);
            object message = New("NetSnapshotMessage", (uint)5, (byte)1,
                (byte)0, 10f, teams, entities, false);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeSnapshot", message);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeSnapshot", args), Is.True);
            Assert.That(Get(args[3], "Full"), Is.False);
            byte[] legacy = (byte[])payload.Clone();
            Array.Resize(ref legacy, payload.Length - 1);
            object[] legacyArgs = { legacy, 0, legacy.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeSnapshot", legacyArgs), Is.True);
            Assert.That(Get(legacyArgs[3], "Full"), Is.True);
            Assert.That(RuntimeType("NetworkMatchHost").GetField("_lastEntities",
                BindingFlags.NonPublic | BindingFlags.Instance), Is.Not.Null);
        }

        [Test]
        public void ClientPredictionExposesCorrectionContract()
        {
            Type prediction = RuntimeType("NetworkClientPrediction");
            Assert.That(prediction.GetMethod("ApplyAuthoritative"), Is.Not.Null);
            Assert.That(prediction.GetField("CorrectionThreshold",
                BindingFlags.NonPublic | BindingFlags.Static), Is.Not.Null);
            Assert.That(RuntimeType("NetworkInterpolator").GetProperty("SkipLocalPlayer"),
                Is.Not.Null);
            Assert.That(RuntimeType("NetworkClientSimulationGate").GetField(
                "_disabledController", BindingFlags.NonPublic | BindingFlags.Instance),
                Is.Null);
        }

        [Test]
        public void AppearanceDetailRoundTripsAndBuildsLoadout()
        {
            object detail = New("NetAppearanceDetailMessage",
                "p01", "character.anbi", "glove.default",
                "{\"Version\":2,\"Bindings\":[],\"Hosts\":[]}",
                "{\"Version\":1}");
            byte[] payload = (byte[])Static("NetProtocol", "EncodeAppearanceDetail", detail);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeAppearanceDetail", args), Is.True);
            Assert.That(Get(args[3], "ParticipantId"), Is.EqualTo("p01"));
            Assert.That(Get(args[3], "ModelId"), Is.EqualTo("character.anbi"));
            Assert.That((string)Get(args[3], "AccessoriesJson"), Does.Contain("Bindings"));
            Type dictType = typeof(Dictionary<,>).MakeGenericType(
                typeof(string), RuntimeType("NetAppearanceDetailMessage"));
            System.Collections.IDictionary details =
                (System.Collections.IDictionary)Activator.CreateInstance(dictType);
            details["p01"] = args[3];
            IList participants = (IList)Static("NetworkRoomSync", "BuildParticipants",
                CreateRoster(), "p01", details);
            Assert.That(participants.Count, Is.EqualTo(2));
            Assert.That(Get(participants[1], "Accessories"), Is.Not.Null);
            Assert.That(Get(participants[1], "Loadout"), Is.Not.Null);
            Assert.That(Get(participants[0], "Accessories"), Is.Not.Null);
        }

        [Test]
        public void InputBatchRoundTripsBaseSequence()
        {
            Type commandType = RuntimeType("NetInputCommand");
            Array commands = Array.CreateInstance(commandType, 2);
            commands.SetValue(New("NetInputCommand", (byte)0, (byte)1, Vector2.zero), 0);
            commands.SetValue(New("NetInputCommand", (byte)4, (byte)0, Vector2.zero), 1);
            object batch = New("NetInputBatchMessage",
                (uint)17, (byte)3, commands, (uint)42);
            byte[] payload = (byte[])Static("NetProtocol", "EncodeInputBatch", batch);
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeInputBatch", args), Is.True);
            Assert.That(Get(args[3], "BaseSequence"), Is.EqualTo((uint)42));
            Assert.That(Get(args[3], "Sequence"), Is.EqualTo((uint)17));
            byte[] legacy = (byte[])payload.Clone();
            Array.Resize(ref legacy, payload.Length - 4);
            object[] legacyArgs = { legacy, 0, legacy.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeInputBatch", legacyArgs), Is.True);
            Assert.That(Get(legacyArgs[3], "BaseSequence"), Is.EqualTo((uint)17));
            Assert.That((int)RuntimeType("NetConstants").GetField("InputRedundancyCommands",
                BindingFlags.Public | BindingFlags.Static).GetValue(null),
                Is.GreaterThan(0));
            Assert.That((int)RuntimeType("NetConstants").GetField("SnapshotBufferSize",
                BindingFlags.Public | BindingFlags.Static).GetValue(null),
                Is.GreaterThan(0));
            Assert.That(RuntimeType("NetworkMatchHost").GetField("_inputSequences",
                BindingFlags.NonPublic | BindingFlags.Instance), Is.Not.Null);
        }

        [Test]
        public void BombEventAndEconomyUpdateRoundTrip()
        {
            object bombEvent = New("NetBombEventMessage",
                (byte)1, (byte)3, (byte)1, 0);
            byte[] eventPayload = (byte[])Static("NetProtocol", "EncodeBombEvent", bombEvent);
            object[] eventArgs = { eventPayload, 0, eventPayload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeBombEvent", eventArgs), Is.True);
            Assert.That(Get(eventArgs[3], "Kind"), Is.EqualTo((byte)1));
            Assert.That(Get(eventArgs[3], "Slot"), Is.EqualTo((byte)3));
            Assert.That(Get(eventArgs[3], "SiteIndex"), Is.EqualTo((byte)1));
            object economy = New("NetEconomyUpdateMessage",
                (byte)2, 2750, 65f, true, 42.5f);
            byte[] economyPayload =
                (byte[])Static("NetProtocol", "EncodeEconomyUpdate", economy);
            object[] economyArgs = { economyPayload, 0, economyPayload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeEconomyUpdate", economyArgs), Is.True);
            Assert.That(Get(economyArgs[3], "Money"), Is.EqualTo(2750));
            Assert.That(Get(economyArgs[3], "Helmet"), Is.True);
            Assert.That(Get(economyArgs[3], "HelmetDurability"), Is.EqualTo(42.5f));
            Static("NetworkBombView", "ApplyEconomy", economyArgs[3]);
            object[] moneyArgs = { 2, 0 };
            Assert.That(Static("NetworkBombView", "TryGetMoney", moneyArgs), Is.True);
            Assert.That(moneyArgs[1], Is.EqualTo(2750));
            object[] viewArgs = { 2, null };
            Assert.That(Static("NetworkBombView", "TryGetEconomy", viewArgs), Is.True);
            Assert.That(Get(viewArgs[1], "Armor"), Is.EqualTo(65f));
            Static("NetworkBombView", "Clear");
            Assert.That(RuntimeType("MatchManager").GetMethod("ApplyNetworkBombEvent"),
                Is.Not.Null);
            Assert.That(RuntimeType("MatchManager").GetEvent("BombExploded"), Is.Not.Null);
        }

        [Test]
        public void BombShopPurchaseRoundTripsAndClientViewExposesCatalog()
        {
            byte[] payload = (byte[])Static("NetProtocol", "EncodeShopPurchase", "ak");
            object[] args = { payload, 0, payload.Length, null };
            Assert.That(Static("NetProtocol", "TryDecodeShopPurchase", args), Is.True);
            Assert.That(args[3], Is.EqualTo("ak"));
            object[] shortArgs = { new byte[2], 0, 2, null };
            Assert.That(Static("NetProtocol", "TryDecodeShopPurchase", shortArgs), Is.False);
            Type shopView = RuntimeType("NetworkBombShopView");
            Assert.That(shopView.GetEvent("CatalogReady"), Is.Not.Null);
            Assert.That(shopView.GetProperty("IsReady"), Is.Not.Null);
            Assert.That(shopView.GetProperty("ShopItems"), Is.Not.Null);
            Assert.That(RuntimeType("NetworkBombView").GetEvent("Updated"), Is.Not.Null);
            Type shopCtrl = RuntimeType("NetworkBombShopCtrl");
            Assert.That(shopCtrl, Is.Not.Null);
            Assert.That(shopCtrl.GetMethod("TryOpenShop",
                BindingFlags.NonPublic | BindingFlags.Instance), Is.Not.Null);
        }

        [Test]
        public void PreparationProgressAndWarmupContracts()
        {
            Assert.That(RuntimeType("MatchPrewarmSystem").GetProperty("Progress01"), Is.Not.Null);
            Assert.That(RuntimeType("MatchManager").GetProperty("PreparationProgress"), Is.Not.Null);
            Assert.That((string)RuntimeType("ScoreboardUI").GetField("PreparingMessage",
                BindingFlags.NonPublic | BindingFlags.Static).GetValue(null),
                Is.EqualTo("比赛准备中"));
            Assert.That(RuntimeType("MatchManager").GetMethod("SetWarmupRespawnPolicy",
                BindingFlags.NonPublic | BindingFlags.Instance), Is.Not.Null);
        }
    }
}
