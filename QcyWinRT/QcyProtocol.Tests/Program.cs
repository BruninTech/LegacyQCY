using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using QcyWinRT.Protocol;

namespace QcyProtocol.Tests
{
    internal static class Program
    {
        private static int passedCount;
        private static int failedCount;

        private static int Main(string[] args)
        {
            RunTest("ProtocolConstants_UuidsAndHex", TestProtocolConstants);
            RunTest("FrameCodec_EncodeSingleAndBoundary", TestFrameCodecEncode);
            RunTest("FrameCodec_DecodeSingleAndConcatenated", TestFrameCodecDecode);
            RunTest("FrameCodec_RejectsInvalidFrames", TestFrameCodecErrors);
            RunTest("AncState_TripletsAndWriteFrames", TestAncState);
            RunTest("BatteryAndFirmware_Parsing", TestBatteryAndFirmware);
            RunTest("EqPresets_MetadataAnd147ByteFrames", TestEqPresetsMetadataAndFrames);
            RunTest("EqPresets_MatchObjcSourceByteForByte", TestEqPresetsAgainstObjcSource);
            RunTest("TouchControls_GuardsAndRestore", TestTouchControls);
            RunTest("BackupSnapshot_SaveOnceAndSerialization", TestBackupSnapshot);

            Console.WriteLine();
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "Test Summary: {0} passed, {1} failed",
                passedCount,
                failedCount));

            return failedCount == 0 ? 0 : 1;
        }

        private static void RunTest(string name, Action test)
        {
            try
            {
                test();
                passedCount++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                failedCount++;
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void AssertEqual(object expected, object actual, string message)
        {
            if (!object.Equals(expected, actual))
            {
                throw new InvalidOperationException(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} (expected={1}, actual={2})",
                    message,
                    expected ?? "<null>",
                    actual ?? "<null>"));
            }
        }

        private static void AssertBytesEqual(byte[] expected, byte[] actual, string message)
        {
            if (expected == null || actual == null)
            {
                throw new InvalidOperationException(message + " (null array)");
            }
            if (expected.Length != actual.Length)
            {
                throw new InvalidOperationException(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} (expected len={1}, actual len={2})",
                    message,
                    expected.Length,
                    actual.Length));
            }
            for (int i = 0; i < expected.Length; i++)
            {
                if (expected[i] != actual[i])
                {
                    throw new InvalidOperationException(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} (mismatch at byte {1}: expected 0x{2:X2}, actual 0x{3:X2})",
                        message,
                        i,
                        expected[i],
                        actual[i]));
                }
            }
        }

        private static void TestProtocolConstants()
        {
            AssertEqual(new Guid("0000A001-0000-1000-8000-00805F9B34FB"), QcyProtocolConstants.ServiceUuidPrimary, "A001 GUID");
            AssertEqual(new Guid("00007033-0000-1000-8000-00805F9B34FB"), QcyProtocolConstants.ServiceUuidSecondary, "7033 GUID");
            AssertEqual(new Guid("0000A002-0000-1000-8000-00805F9B34FB"), QcyProtocolConstants.ServiceUuidJL, "A002 GUID");

            AssertEqual("A001", QcyProtocolConstants.FormatGuid(QcyProtocolConstants.ServiceUuidPrimary), "FormatGuid A001");
            AssertEqual("000D", QcyProtocolConstants.FormatGuid(QcyProtocolConstants.CharUuidKeyFunc), "FormatGuid 000D");
            AssertTrue(QcyProtocolConstants.GuidMatchesShortCode(QcyProtocolConstants.CharUuidCommand, "1001"), "Match 1001");
            AssertTrue(!QcyProtocolConstants.GuidMatchesShortCode(QcyProtocolConstants.CharUuidCommand, "1002"), "Mismatch 1002");

            byte[] sample = new byte[] { 0xFF, 0x05, 0x17, 0x03, 0x01, 0x05, 0x00 };
            string hex = QcyProtocolConstants.ToHexString(sample);
            AssertEqual("FF 05 17 03 01 05 00", hex, "ToHexString");
            AssertBytesEqual(sample, QcyProtocolConstants.FromHexString(hex), "FromHexString");
            AssertEqual("<empty>", QcyProtocolConstants.ToHexString(new byte[0]), "Empty hex");
        }

        private static void TestFrameCodecEncode()
        {
            byte[] ancFrame = QcyFrameCodec.Encode(0x17, new byte[] { 0x01, 0x05, 0x00 });
            AssertBytesEqual(
                new byte[] { 0xFF, 0x05, 0x17, 0x03, 0x01, 0x05, 0x00 },
                ancFrame,
                "ANC Adaptive frame");

            byte[] emptyParams = QcyFrameCodec.Encode(0x28, null);
            AssertBytesEqual(
                new byte[] { 0xFF, 0x02, 0x28, 0x00 },
                emptyParams,
                "Zero-length params frame");

            byte[] maxParams = new byte[253];
            byte[] maxFrame = QcyFrameCodec.Encode(0x22, maxParams);
            AssertTrue(maxFrame != null && maxFrame.Length == 257, "Max 253-byte params accepted");
            AssertEqual((byte)255, maxFrame[1], "Max bodyLen = 255");

            byte[] tooLong = new byte[254];
            AssertTrue(QcyFrameCodec.Encode(0x22, tooLong) == null, "254-byte params must return null");
        }

        private static void TestFrameCodecDecode()
        {
            string err;
            byte[] single = new byte[] { 0xFF, 0x03, 0x28, 0x01, 0x01 };
            IList<QcyFrameBlock> blocks = QcyFrameCodec.ParseFrame(single, out err);
            AssertTrue(blocks != null && err == null, "Single TLV parse succeeds");
            AssertEqual(1, blocks.Count, "Single TLV block count");
            AssertEqual((byte)0x28, blocks[0].Opcode, "Single TLV opcode");
            AssertBytesEqual(new byte[] { 0x01 }, blocks[0].Params, "Single TLV params");

            // Concatenated TLV frame (e.g. state sync read on A001/1002)
            byte[] multi = new byte[]
            {
                0xFF, 0x08,
                0x17, 0x03, 0x01, 0x05, 0x00,
                0x28, 0x01, 0x01
            };
            IList<QcyFrameBlock> multiBlocks = QcyFrameCodec.ParseFrame(multi, out err);
            AssertTrue(multiBlocks != null && err == null, "Concatenated TLV parse succeeds");
            AssertEqual(2, multiBlocks.Count, "Concatenated TLV block count");
            AssertEqual((byte)0x17, multiBlocks[0].Opcode, "Block 0 opcode");
            AssertBytesEqual(new byte[] { 0x01, 0x05, 0x00 }, multiBlocks[0].Params, "Block 0 params");
            AssertEqual((byte)0x28, multiBlocks[1].Opcode, "Block 1 opcode");
            AssertBytesEqual(new byte[] { 0x01 }, multiBlocks[1].Params, "Block 1 params");
        }

        private static void TestFrameCodecErrors()
        {
            string err;
            AssertTrue(QcyFrameCodec.ParseFrame(null, out err) == null && err.Contains("too short"), "Null rejected");
            AssertTrue(QcyFrameCodec.ParseFrame(new byte[] { 0xFF, 0x01, 0x17 }, out err) == null && err.Contains("too short"), "Short rejected");
            AssertTrue(QcyFrameCodec.ParseFrame(new byte[] { 0xFE, 0x02, 0x17, 0x00 }, out err) == null && err.Contains("Invalid frame header"), "Bad header rejected");
            AssertTrue(QcyFrameCodec.ParseFrame(new byte[] { 0xFF, 0x09, 0x17, 0x00 }, out err) == null && err.Contains("Length mismatch"), "Length mismatch rejected");
            AssertTrue(QcyFrameCodec.ParseFrame(new byte[] { 0xFF, 0x03, 0x17, 0x01, 0x00, 0x28 }, out err) == null || err != null, "Odd trailing bytes rejected");
            AssertTrue(QcyFrameCodec.ParseFrame(new byte[] { 0xFF, 0x02, 0x17, 0x05 }, out err) == null && err.Contains("Truncated TLV payload"), "Truncated payload rejected");
            AssertTrue(QcyFrameCodec.ParseFrame(new byte[] { 0xFF, 0x03, 0x17, 0x00, 0x28 }, out err) == null && err.Contains("Truncated TLV header"), "Truncated TLV header rejected");
        }

        private static void TestAncState()
        {
            AssertBytesEqual(
                new byte[] { 0xFF, 0x05, 0x17, 0x03, 0x01, 0x05, 0x00 },
                QcyAncState.WriteFrameForTopLevelMode(QcyAncMode.Anc),
                "ANC Adaptive wire bytes");
            AssertBytesEqual(
                new byte[] { 0xFF, 0x05, 0x17, 0x03, 0x03, 0x02, 0x00 },
                QcyAncState.WriteFrameForTopLevelMode(QcyAncMode.Transparency),
                "Transparency wire bytes");
            AssertBytesEqual(
                new byte[] { 0xFF, 0x05, 0x17, 0x03, 0x02, 0x00, 0x00 },
                QcyAncState.WriteFrameForTopLevelMode(QcyAncMode.Off),
                "Off wire bytes");
            AssertTrue(QcyAncState.WriteFrameForTopLevelMode(QcyAncMode.Unknown) == null, "Unknown mode has no write frame");

            QcyAncState indoor = QcyAncState.FromTriplet(0x01, 0x01, 0x02);
            AssertEqual(QcyAncMode.Anc, indoor.TopLevelMode, "Indoor top-level mode");
            AssertEqual("ANC (Indoor L3)", indoor.SceneDescription, "Indoor level formatting");

            QcyAncState wind = QcyAncState.FromTriplet(0x01, 0x04, 0x00);
            AssertEqual("ANC (Wind)", wind.SceneDescription, "Wind description");

            QcyAncState ambient = QcyAncState.FromTriplet(0x03, 0x01, 0x04);
            AssertEqual(QcyAncMode.Transparency, ambient.TopLevelMode, "Ambient top-level mode");
            AssertEqual("Transparency (Ambient L4)", ambient.SceneDescription, "Ambient description");
        }

        private static void TestBatteryAndFirmware()
        {
            QcyBatteryStatus bat = QcyBatteryStatus.FromData(new byte[] { 0x5A, 0xD0, 0x00 });
            AssertTrue(bat.IsValid && !bat.IsUnexpectedLength, "3-byte battery valid");
            AssertEqual(90, bat.LeftPercent, "Left 90%");
            AssertTrue(!bat.LeftCharging, "Left not charging");
            AssertEqual(80, bat.RightPercent, "Right 80% (0xD0 & 0x7F)");
            AssertTrue(bat.RightCharging, "Right charging bit 7");
            AssertEqual("90%", bat.FormatSlot(bat.LeftRaw, bat.LeftPercent, bat.LeftCharging), "Format left");
            AssertEqual("80% (Charging)", bat.FormatSlot(bat.RightRaw, bat.RightPercent, bat.RightCharging), "Format right");
            AssertEqual("\u2014", bat.FormatSlot(bat.CaseRaw, bat.CasePercent, bat.CaseCharging), "Format 0x00 case");

            QcyBatteryStatus invalidBat = QcyBatteryStatus.FromData(new byte[] { 0x50, 0x50 });
            AssertTrue(!invalidBat.IsValid, "2-byte battery invalid");
            AssertEqual("--", invalidBat.FormatSlot(0, 0, false), "Invalid battery slot");

            QcyFirmwareVersion fw6 = QcyFirmwareVersion.FromData(new byte[] { 0x02, 0x00, 0x06, 0x02, 0x00, 0x06 });
            AssertTrue(fw6.IsValid && fw6.HasRightVersion && !fw6.IsUnexpectedLength, "6-byte firmware valid");
            AssertEqual("2.0.6", fw6.LeftVersion, "FW left");
            AssertEqual("2.0.6", fw6.RightVersion, "FW right");

            QcyFirmwareVersion fw3 = QcyFirmwareVersion.FromData(new byte[] { 0x02, 0x00, 0x06 });
            AssertTrue(fw3.IsValid && !fw3.HasRightVersion && !fw3.IsUnexpectedLength, "3-byte firmware valid");
        }

        private static void TestEqPresetsMetadataAndFrames()
        {
            byte[] expectedIds = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x0A };
            string[] expectedNames = new string[]
            {
                "Default",
                "Popular",
                "Bass Boost",
                "Rock",
                "Soft",
                "Classic",
                "Spatial Audio"
            };

            QcyEqPreset[] all = QcyEqPresets.AllPresets();
            AssertEqual(7, all.Length, "7 EQ presets");

            for (int i = 0; i < all.Length; i++)
            {
                QcyEqPreset preset = all[i];
                byte id = QcyEqPresets.PresetIdForPreset(preset);
                AssertEqual(expectedIds[i], id, "Preset ID for " + preset);
                AssertEqual(expectedNames[i], QcyEqPresets.DisplayNameForPreset(preset), "Display name for " + preset);

                byte[] table = QcyEqPresets.TableDataForPreset(preset);
                AssertTrue(table != null && table.Length == 142, "142-byte table for " + preset);

                byte[] frame = QcyEqPresets.WriteFrameForPreset(preset);
                AssertTrue(frame != null && frame.Length == 147, "147-byte frame for " + preset);
                AssertEqual((byte)0xFF, frame[0], "Frame header 0xFF");
                AssertEqual((byte)0x91, frame[1], "Frame bodyLen 0x91 (145)");
                AssertEqual((byte)0x22, frame[2], "Frame opcode 0x22");
                AssertEqual((byte)0x8F, frame[3], "Frame paramLen 0x8F (143)");
                AssertEqual(id, frame[4], "Frame preset ID");

                byte[] slice = new byte[142];
                Buffer.BlockCopy(frame, 5, slice, 0, 142);
                AssertBytesEqual(table, slice, "Frame payload matches table for " + preset);

                string parseErr;
                IList<QcyFrameBlock> parsed = QcyFrameCodec.ParseFrame(frame, out parseErr);
                AssertTrue(parsed != null && parsed.Count == 1 && parseErr == null, "EQ frame parses cleanly");
                AssertEqual((byte)0x22, parsed[0].Opcode, "Parsed opcode 0x22");
                AssertEqual(143, parsed[0].Params.Length, "Parsed params 143B");
            }
        }

        private static void TestEqPresetsAgainstObjcSource()
        {
            string objcPath = LocateObjcEqPresetsFile();
            string objcText = File.ReadAllText(objcPath);

            var mapping = new KeyValuePair<string, QcyEqPreset>[]
            {
                new KeyValuePair<string, QcyEqPreset>("DEFAULT", QcyEqPreset.Default),
                new KeyValuePair<string, QcyEqPreset>("POPULAR", QcyEqPreset.Popular),
                new KeyValuePair<string, QcyEqPreset>("BASS_BOOST", QcyEqPreset.BassBoost),
                new KeyValuePair<string, QcyEqPreset>("ROCK", QcyEqPreset.Rock),
                new KeyValuePair<string, QcyEqPreset>("SOFT", QcyEqPreset.Soft),
                new KeyValuePair<string, QcyEqPreset>("CLASSIC", QcyEqPreset.Classic),
                new KeyValuePair<string, QcyEqPreset>("SPATIAL", QcyEqPreset.Spatial)
            };

            for (int i = 0; i < mapping.Length; i++)
            {
                string objcKey = mapping[i].Key;
                QcyEqPreset preset = mapping[i].Value;

                Match tableMatch = Regex.Match(
                    objcText,
                    @"static\s+const\s+uint8_t\s+kQCYEQTable_" + objcKey + @"\[142\]\s*=\s*\{(.*?)\};",
                    RegexOptions.Singleline);
                AssertTrue(tableMatch.Success, "Found ObjC table for " + objcKey);

                MatchCollection hexMatches = Regex.Matches(tableMatch.Groups[1].Value, @"0x([0-9a-fA-F]{2})");
                AssertEqual(142, hexMatches.Count, "ObjC byte count for " + objcKey);

                byte[] expected = new byte[142];
                for (int b = 0; b < 142; b++)
                {
                    expected[b] = byte.Parse(hexMatches[b].Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }

                byte[] actual = QcyEqPresets.TableDataForPreset(preset);
                AssertBytesEqual(expected, actual, "ObjC vs C# EQ table for " + objcKey);
            }
        }

        private static string LocateObjcEqPresetsFile()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8; i++)
            {
                string directCandidate = Path.Combine(dir, "Sources", "Protocol", "QCYEQPresets.m");
                if (File.Exists(directCandidate))
                {
                    return directCandidate;
                }
                string nestedCandidate = Path.Combine(dir, "LegacyQCY", "Sources", "Protocol", "QCYEQPresets.m");
                if (File.Exists(nestedCandidate))
                {
                    return nestedCandidate;
                }
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null)
                {
                    break;
                }
                dir = parent.FullName;
            }
            throw new FileNotFoundException("Could not locate Sources/Protocol/QCYEQPresets.m");
        }

        private static void TestTouchControls()
        {
            AssertEqual(6, QcyTouchControls.AllWritableSlots().Length, "6 writable slots");
            AssertEqual(7, QcyTouchControls.PickerActions().Length, "7 picker actions (0x00..0x06)");

            for (byte slot = 0x01; slot <= 0x06; slot++)
            {
                AssertTrue(QcyTouchControls.IsWritableSlot(slot), "Slot writable: " + slot);
            }
            AssertTrue(!QcyTouchControls.IsWritableSlot(0x00), "Slot 0x00 not writable");
            AssertTrue(!QcyTouchControls.IsWritableSlot(0x07), "Slot 0x07 not writable");
            AssertTrue(!QcyTouchControls.IsWritableSlot(0x08), "Slot 0x08 not writable");

            AssertTrue(QcyTouchControls.IsAllowedPickerAction(0x00), "Action 0x00 allowed");
            AssertTrue(QcyTouchControls.IsAllowedPickerAction(0x06), "Action 0x06 allowed");
            AssertTrue(!QcyTouchControls.IsAllowedPickerAction(0x07), "Action 0x07 omitted");
            AssertTrue(!QcyTouchControls.IsAllowedPickerAction(0x0B), "Action 0x0B omitted");

            AssertTrue(QcyTouchControls.WritePayloadForSlot(0x07, 0x01) == null, "Write payload rejects slot 0x07");
            AssertBytesEqual(new byte[] { 0x03, 0x01 }, QcyTouchControls.WritePayloadForSlot(0x03, 0x01), "Write payload 2 bytes");

            byte[] sample20 = new byte[]
            {
                0x01, 0x00, 0x02, 0x00, 0x03, 0x01, 0x04, 0x01, 0x05, 0x02,
                0x06, 0x03, 0x07, 0x07, 0x08, 0x0B, 0x00, 0x00, 0x00, 0x00
            };
            QcyTouchControlMap map = QcyTouchControlMap.FromData(sample20);
            AssertEqual("No action", map.DisplayActionForSlot(QcyTouchSlot.LeftSingle), "L1");
            AssertEqual("Play / Pause", map.DisplayActionForSlot(QcyTouchSlot.LeftDouble), "L2");
            AssertEqual("Previous track", map.DisplayActionForSlot(QcyTouchSlot.LeftTriple), "L3");
            AssertEqual("Next track", map.DisplayActionForSlot(QcyTouchSlot.RightTriple), "R3");

            string summary = map.DecodedLogSummary();
            AssertTrue(summary.Contains("unmapped:[07=0x07, 08=0x0B]"), "Decoded summary logs unmapped 07/08");

            IList<byte[]> restores = QcyTouchControls.RestorePayloadsFromBackupData(sample20);
            AssertEqual(6, restores.Count, "Restore yields 6 payloads (slots 0x01..0x06 only)");
            AssertBytesEqual(new byte[] { 0x01, 0x00 }, restores[0], "Restore slot 1");
            AssertBytesEqual(new byte[] { 0x06, 0x03 }, restores[5], "Restore slot 6");
        }

        private static void TestBackupSnapshot()
        {
            QcyBackupSnapshot snap = new QcyBackupSnapshot();
            AssertTrue(!snap.HasCompleteBackup, "Initially incomplete");

            byte[] eq1 = new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
            byte[] eq2 = new byte[] { 0x02, 0x01 };
            DateTimeOffset ts = new DateTimeOffset(2026, 12, 16, 14, 0, 0, TimeSpan.Zero);

            AssertTrue(snap.SaveInitialEqDataIfNeeded(eq1, "dev\"A\\B", ts), "First EQ save succeeds");
            AssertTrue(!snap.SaveInitialEqDataIfNeeded(eq2, "other", ts), "Second EQ save ignored");
            AssertTrue(!snap.HasCompleteBackup, "Still incomplete without 000D");

            byte[] touch1 = new byte[] { 0x01, 0x00, 0x02, 0x00, 0x03, 0x01, 0x04, 0x01, 0x05, 0x02, 0x06, 0x03 };
            AssertTrue(snap.SaveInitialTouchDataIfNeeded(touch1, "dev\"A\\B", ts), "First Touch save succeeds");
            AssertTrue(!snap.SaveInitialTouchDataIfNeeded(new byte[] { 0x01, 0x05 }, "dev\"A\\B", ts), "Second Touch save ignored");
            AssertTrue(snap.HasCompleteBackup, "Complete after both saved");

            string json = snap.ToJson();
            QcyBackupSnapshot reloaded = QcyBackupSnapshot.FromJson(json);
            AssertTrue(reloaded.HasCompleteBackup, "Reloaded snapshot complete");
            AssertEqual("dev\"A\\B", reloaded.SavedDeviceId, "Reloaded deviceId preserves escapes");
            AssertBytesEqual(eq1, reloaded.SavedEqData, "Reloaded 000B bytes");
            AssertBytesEqual(touch1, reloaded.SavedTouchData, "Reloaded 000D bytes");

            string text = snap.ToHumanReadableText();
            AssertTrue(text.Contains("eq000B_len: 11"), "Text includes eq length");
            AssertTrue(text.Contains("touch000D_len: 12"), "Text includes touch length");
        }
    }
}
