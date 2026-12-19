(function (root) {
  'use strict';

  const CONSTANTS = Object.freeze({
    MANUFACTURER_ID_PRIMARY: 0x521c,
    MANUFACTURER_ID_ALTERNATE: 0x522c,
    VENDOR_ID_MELOBUDS_PRO: 0x4d4a,

    SERVICE_PRIMARY: 0xa001,
    SERVICE_SECONDARY: 0x7033,
    SERVICE_JL: 0xa002,
    OPTIONAL_SERVICES: Object.freeze([0xa001, 0x7033, 0xa002]),

    CHAR_COMMAND: 0x1001,
    CHAR_NOTIFY: 0x1002,
    CHAR_VERSION: 0x0007,
    CHAR_BATTERY: 0x0008,
    CHAR_EQ: 0x000b,
    CHAR_KEY_FUNC: 0x000d,

    FRAME_HEADER: 0xff,
    OPCODE_ANC_SETTING: 0x17,
    OPCODE_MULTIEQ2: 0x22,
    OPCODE_ANC_RESULT: 0x28,

    EQ_TABLE_LENGTH: 142,
    EQ_FRAME_LENGTH: 147,

    CONNECT_MAX_RETRIES: 3,
    CONNECT_RETRY_DELAYS_MS: Object.freeze([600, 1200, 2000]),
    ANC_CONFIRM_TIMEOUT_MS: 10000,
    TOUCH_POST_WRITE_READ_DELAY_MS: 300,
    TOUCH_RESTORE_STEP_DELAY_MS: 250,
    TOUCH_RESTORE_POST_DELAY_MS: 350,
    TOUCH_READ_TIMEOUT_MS: 3000,

    BACKUP_STORAGE_KEY: 'legacyqcy.web.initialBackup.v1',
    LAST_SENT_EQ_STORAGE_KEY: 'legacyqcy.web.lastSentEQPreset.v1',
  });

  /**
   * Convert DataView / TypedArray / ArrayBuffer / Array<number> into a Uint8Array.
   */
  function toUint8Array(data) {
    if (!data) {
      return new Uint8Array(0);
    }
    if (data instanceof Uint8Array) {
      return new Uint8Array(data);
    }
    if (ArrayBuffer.isView(data)) {
      return new Uint8Array(data.buffer, data.byteOffset, data.byteLength);
    }
    if (data instanceof ArrayBuffer) {
      return new Uint8Array(data);
    }
    if (Array.isArray(data)) {
      return Uint8Array.from(data.map((b) => Number(b) & 0xff));
    }
    return new Uint8Array(0);
  }

  function hexByte(value) {
    return (Number(value) & 0xff).toString(16).toUpperCase().padStart(2, '0');
  }

  function bytesToHex(data, separator = ' ') {
    const bytes = toUint8Array(data);
    if (bytes.length === 0) {
      return '<empty>';
    }
    const parts = new Array(bytes.length);
    for (let i = 0; i < bytes.length; i += 1) {
      parts[i] = hexByte(bytes[i]);
    }
    return parts.join(separator);
  }

  function hexToBytes(hex) {
    if (typeof hex !== 'string') {
      return new Uint8Array(0);
    }
    const cleaned = hex.replace(/[^0-9a-fA-F]/g, '');
    if (cleaned.length === 0 || cleaned.length % 2 !== 0) {
      return new Uint8Array(0);
    }
    const out = new Uint8Array(cleaned.length / 2);
    for (let i = 0; i < out.length; i += 1) {
      out[i] = parseInt(cleaned.slice(i * 2, i * 2 + 2), 16);
    }
    return out;
  }

  function formatUUID(uuid) {
    if (uuid === null || uuid === undefined) {
      return '<nil>';
    }
    if (typeof uuid === 'number') {
      return uuid.toString(16).toUpperCase().padStart(4, '0');
    }
    const text = String(uuid).trim().toUpperCase();
    const baseMatch = /^0000([0-9A-F]{4})-0000-1000-8000-00805F9B34FB$/.exec(text);
    if (baseMatch) {
      return baseMatch[1];
    }
    return text;
  }

  function uuidMatchesShortCode(uuid, shortCode) {
    if (uuid === null || uuid === undefined || shortCode === null || shortCode === undefined) {
      return false;
    }
    const target = typeof shortCode === 'number'
      ? shortCode.toString(16).toUpperCase().padStart(4, '0')
      : String(shortCode).trim().toUpperCase().replace(/^0X/, '').padStart(4, '0');
    const formatted = formatUUID(uuid);
    if (formatted === target) {
      return true;
    }
    return formatted === `0000${target}-0000-1000-8000-00805F9B34FB`;
  }

  function formatCharProperties(props) {
    if (!props || typeof props !== 'object') {
      return 'None';
    }
    const flags = [];
    if (props.broadcast) flags.push('Broadcast');
    if (props.read) flags.push('Read');
    if (props.writeWithoutResponse) flags.push('WriteNoResp');
    if (props.write) flags.push('Write');
    if (props.notify) flags.push('Notify');
    if (props.indicate) flags.push('Indicate');
    if (props.authenticatedSignedWrites) flags.push('AuthSignedWrite');
    if (props.reliableWrite) flags.push('ReliableWrite');
    if (props.writableAuxiliaries) flags.push('WritableAux');
    return flags.length > 0 ? flags.join(', ') : 'None';
  }

  // ---------------------------------------------------------------------------
  // 0xFF-framed TLV codec: FF <len> (<opcode> <dlen> <params...>)+
  // where <len> = total_bytes - 2.
  // ---------------------------------------------------------------------------
  const FrameCodec = Object.freeze({
    encodeOpcode(opcode, params) {
      const paramBytes = toUint8Array(params);
      const paramLen = paramBytes.length;
      if (paramLen > 253) {
        return null;
      }
      const bodyLen = 2 + paramLen;
      const packet = new Uint8Array(2 + bodyLen);
      packet[0] = CONSTANTS.FRAME_HEADER;
      packet[1] = bodyLen & 0xff;
      packet[2] = opcode & 0xff;
      packet[3] = paramLen & 0xff;
      if (paramLen > 0) {
        packet.set(paramBytes, 4);
      }
      return packet;
    },

    parseFrame(data) {
      const bytes = toUint8Array(data);
      if (bytes.length < 4) {
        return { ok: false, blocks: [], error: `Frame too short (${bytes.length} bytes)` };
      }
      if (bytes[0] !== CONSTANTS.FRAME_HEADER) {
        return {
          ok: false,
          blocks: [],
          error: `Invalid frame header 0x${hexByte(bytes[0])} (expected 0xFF)`,
        };
      }
      const bodyLen = bytes[1];
      if (bodyLen + 2 !== bytes.length) {
        return {
          ok: false,
          blocks: [],
          error: `Length mismatch: bodyLen+2=${bodyLen + 2} != packet=${bytes.length}`,
        };
      }

      const blocks = [];
      let offset = 2;
      while (offset < bytes.length) {
        if (offset + 2 > bytes.length) {
          return {
            ok: false,
            blocks: [],
            error: `Truncated TLV header at offset ${offset}`,
          };
        }
        const opcode = bytes[offset];
        const paramLen = bytes[offset + 1];
        offset += 2;
        if (offset + paramLen > bytes.length) {
          return {
            ok: false,
            blocks: [],
            error: `Truncated TLV payload for opcode 0x${hexByte(opcode)} at offset ${offset}`,
          };
        }
        blocks.push({
          opcode,
          params: bytes.slice(offset, offset + paramLen),
        });
        offset += paramLen;
      }

      if (blocks.length === 0) {
        return { ok: false, blocks: [], error: 'Frame decoded to 0 TLV blocks' };
      }
      return { ok: true, blocks, error: null };
    },
  });

  // ---------------------------------------------------------------------------
  // Models: Battery (0x0008), Firmware (0x0007), ANC state (0x17 / 0x28)
  // ---------------------------------------------------------------------------
  const ANC_MODE = Object.freeze({
    UNKNOWN: 'unknown',
    ANC: 'anc',
    TRANSPARENCY: 'transparency',
    OFF: 'off',
  });

  function decodeBatterySlot(raw) {
    const unavailable = raw === 0x00;
    const charging = (raw & 0x80) !== 0;
    const percent = raw & 0x7f;
    return Object.freeze({ raw, unavailable, charging, percent });
  }

  function formatBatterySlot(slot, isValid) {
    if (!isValid || !slot) {
      return '--';
    }
    if (slot.raw === 0x00) {
      return '\u2014';
    }
    return slot.charging ? `${slot.percent}% (Charging)` : `${slot.percent}%`;
  }

  function logBatterySlot(slot) {
    if (slot.raw === 0x00) {
      return '\u2014 (0x00)';
    }
    return `${slot.percent}% (chg=${slot.charging ? 'YES' : 'NO'}, 0x${hexByte(slot.raw)})`;
  }

  const Models = Object.freeze({
    ANC_MODE,

    parseBatteryStatus(data) {
      const bytes = toUint8Array(data);
      const isValid = bytes.length >= 3;
      const isUnexpectedLength = bytes.length !== 3;
      const left = isValid ? decodeBatterySlot(bytes[0]) : null;
      const right = isValid ? decodeBatterySlot(bytes[1]) : null;
      const caseSlot = isValid ? decodeBatterySlot(bytes[2]) : null;

      const rawHex = bytesToHex(bytes);
      let logSummary;
      if (!isValid) {
        logSummary = `raw=[${rawHex}] (${bytes.length} bytes) -> INVALID (expected >= 3 bytes)`;
      } else {
        logSummary = `raw=[${rawHex}] -> L: ${logBatterySlot(left)} | R: ${logBatterySlot(right)} | Case: ${logBatterySlot(caseSlot)}`;
        if (isUnexpectedLength) {
          logSummary += ` [WARN: unexpected length ${bytes.length} != 3]`;
        }
      }

      return {
        rawBytes: bytes,
        isValid,
        isUnexpectedLength,
        left,
        right,
        case: caseSlot,
        formatLeft: () => formatBatterySlot(left, isValid),
        formatRight: () => formatBatterySlot(right, isValid),
        formatCase: () => formatBatterySlot(caseSlot, isValid),
        logSummary,
      };
    },

    parseFirmwareVersion(data) {
      const bytes = toUint8Array(data);
      const isValid = bytes.length >= 3;
      const hasRightVersion = bytes.length >= 6;
      const isUnexpectedLength = bytes.length !== 3 && bytes.length !== 6;
      const leftVersion = isValid ? `${bytes[0]}.${bytes[1]}.${bytes[2]}` : null;
      const rightVersion = hasRightVersion ? `${bytes[3]}.${bytes[4]}.${bytes[5]}` : null;

      const rawHex = bytesToHex(bytes);
      let logSummary;
      if (!isValid) {
        logSummary = `raw=[${rawHex}] (${bytes.length} bytes) -> INVALID (expected >= 3 bytes)`;
      } else {
        logSummary = `raw=[${rawHex}] -> Left: ${leftVersion}`;
        logSummary += hasRightVersion ? ` | Right: ${rightVersion}` : ' | Right: N/A (3-byte payload)';
        if (isUnexpectedLength) {
          logSummary += ` [WARN: unexpected length ${bytes.length}]`;
        }
      }

      return {
        rawBytes: bytes,
        isValid,
        hasRightVersion,
        isUnexpectedLength,
        leftVersion,
        rightVersion,
        logSummary,
      };
    },

    parseANCState(mode, subScene, noiseValue) {
      const m = mode & 0xff;
      const s = subScene & 0xff;
      const n = noiseValue & 0xff;
      const tripletHex = `${hexByte(m)} ${hexByte(s)} ${hexByte(n)}`;

      let topLevelMode = ANC_MODE.UNKNOWN;
      let sceneDescription = `Unknown (${tripletHex})`;

      if (m === 0x01) {
        topLevelMode = ANC_MODE.ANC;
        if (s === 0x05) {
          sceneDescription = 'ANC (Adaptive)';
        } else if (s === 0x01) {
          sceneDescription = `ANC (Indoor L${n + 1})`;
        } else if (s === 0x02) {
          sceneDescription = `ANC (Commute L${n + 1})`;
        } else if (s === 0x03) {
          sceneDescription = `ANC (Noisy L${n + 1})`;
        } else if (s === 0x04) {
          sceneDescription = 'ANC (Wind)';
        } else {
          sceneDescription = `ANC (${tripletHex})`;
        }
      } else if (m === 0x03) {
        topLevelMode = ANC_MODE.TRANSPARENCY;
        if (s === 0x02) {
          sceneDescription = 'Transparency (Vocal)';
        } else if (s === 0x01) {
          sceneDescription = `Transparency (Ambient L${n})`;
        } else {
          sceneDescription = `Transparency (${tripletHex})`;
        }
      } else if (m === 0x02 && s === 0x00 && n === 0x00) {
        topLevelMode = ANC_MODE.OFF;
        sceneDescription = 'Off (Normal)';
      }

      return Object.freeze({
        topLevelMode,
        modeByte: m,
        subSceneByte: s,
        noiseValueByte: n,
        sceneDescription,
        tripletHex,
      });
    },

    defaultStateForTopLevelMode(mode) {
      if (mode === ANC_MODE.ANC) {
        return Models.parseANCState(0x01, 0x05, 0x00);
      }
      if (mode === ANC_MODE.TRANSPARENCY) {
        return Models.parseANCState(0x03, 0x02, 0x00);
      }
      if (mode === ANC_MODE.OFF) {
        return Models.parseANCState(0x02, 0x00, 0x00);
      }
      return null;
    },

    writeFrameForTopLevelMode(mode) {
      let triplet = null;
      if (mode === ANC_MODE.ANC) {
        triplet = [0x01, 0x05, 0x00];
      } else if (mode === ANC_MODE.TRANSPARENCY) {
        triplet = [0x03, 0x02, 0x00];
      } else if (mode === ANC_MODE.OFF) {
        triplet = [0x02, 0x00, 0x00];
      }
      if (!triplet) {
        return null;
      }
      return FrameCodec.encodeOpcode(CONSTANTS.OPCODE_ANC_SETTING, triplet);
    },

    displayNameForTopLevelMode(mode) {
      if (mode === ANC_MODE.ANC) return 'ANC (Adaptive)';
      if (mode === ANC_MODE.TRANSPARENCY) return 'Transparency';
      if (mode === ANC_MODE.OFF) return 'Off (Normal)';
      return 'Unknown';
    },
  });

  // ---------------------------------------------------------------------------
  // Built-in EQ Presets (opcode 0x22 = MULTIEQ2)
  // Exact 142-byte tables ported from Sources/Protocol/QCYEQPresets.m
  // (originally from allansomensi/qcyx crates/core/src/eq.rs, MIT License).
  // ---------------------------------------------------------------------------
  const EQ_PRESET_LIST = Object.freeze([
    Object.freeze({
      key: 'DEFAULT',
      id: 0x01,
      name: 'Default',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x46, 0x00, 0x04, 0xDC, 0x00, 0xE0, 0xFC, 0x64, 0x00,
        0x00, 0x84, 0x03, 0x38, 0xFF, 0x96, 0x00, 0x00, 0xF0, 0x0A, 0x90, 0x01, 0x64, 0x00, 0x00,
        0xE0, 0x2E, 0x2C, 0x01, 0x50, 0x00, 0x00, 0xB4, 0x14, 0xD4, 0xFE, 0xC8, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
    Object.freeze({
      key: 'POPULAR',
      id: 0x02,
      name: 'Popular',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x28, 0x00, 0x04, 0xDC, 0x00, 0xE0, 0xFC, 0x64, 0x00,
        0x00, 0xF0, 0x0A, 0x5E, 0x01, 0x64, 0x00, 0x00, 0xE0, 0x2E, 0x2C, 0x01, 0x50, 0x00, 0x00,
        0xB4, 0x14, 0xD4, 0xFE, 0xC8, 0x00, 0x00, 0x3C, 0x00, 0xD4, 0xFE, 0x32, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
    Object.freeze({
      key: 'BASS_BOOST',
      id: 0x03,
      name: 'Bass Boost',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x46, 0x00, 0x04, 0xDC, 0x00, 0xE0, 0xFC, 0x64, 0x00,
        0x00, 0xF0, 0x0A, 0x64, 0x00, 0x64, 0x00, 0x00, 0xE0, 0x2E, 0x20, 0x03, 0x50, 0x00, 0x00,
        0xB4, 0x14, 0x0C, 0xFE, 0xC8, 0x00, 0x00, 0x3C, 0x00, 0xF4, 0x01, 0x3C, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
    Object.freeze({
      key: 'ROCK',
      id: 0x04,
      name: 'Rock',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x46, 0x00, 0x04, 0xDC, 0x00, 0x18, 0xFC, 0x64, 0x00,
        0x00, 0xF0, 0x0A, 0xC8, 0x00, 0x64, 0x00, 0x00, 0xE0, 0x2E, 0x2C, 0x01, 0x50, 0x00, 0x00,
        0xB4, 0x14, 0x9C, 0xFF, 0xC8, 0x00, 0x00, 0x3C, 0x00, 0x2C, 0x01, 0x3C, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
    Object.freeze({
      key: 'SOFT',
      id: 0x05,
      name: 'Soft',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x28, 0x00, 0x04, 0xDC, 0x00, 0xE0, 0xFC, 0x64, 0x00,
        0x00, 0xF0, 0x0A, 0x64, 0x00, 0x64, 0x00, 0x00, 0xE0, 0x2E, 0x64, 0x00, 0x50, 0x00, 0x00,
        0xB4, 0x14, 0xD4, 0xFE, 0xC8, 0x00, 0x00, 0x3C, 0x00, 0x38, 0xFF, 0x32, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
    Object.freeze({
      key: 'CLASSIC',
      id: 0x06,
      name: 'Classic',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x46, 0x00, 0x04, 0xDC, 0x00, 0x0C, 0xFE, 0x64, 0x00,
        0x00, 0xF0, 0x0A, 0x64, 0x00, 0x64, 0x00, 0x00, 0xE0, 0x2E, 0x64, 0x00, 0x50, 0x00, 0x00,
        0xB4, 0x14, 0x0C, 0xFE, 0xC8, 0x00, 0x00, 0x3C, 0x00, 0xC8, 0x00, 0x3C, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
    Object.freeze({
      key: 'SPATIAL',
      id: 0x0a,
      name: 'Spatial Audio',
      table: Uint8Array.from([
        0x00, 0x00, 0x1E, 0x00, 0x00, 0x00, 0x46, 0x00, 0x04, 0xDC, 0x00, 0xE0, 0xFC, 0x64, 0x00,
        0x00, 0x84, 0x03, 0x38, 0xFF, 0x96, 0x00, 0x00, 0xF0, 0x0A, 0x90, 0x01, 0x64, 0x00, 0x00,
        0xE0, 0x2E, 0x2C, 0x01, 0x50, 0x00, 0x00, 0xB4, 0x14, 0xD4, 0xFE, 0xC8, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF,
      ]),
    }),
  ]);

  const EQ_BY_KEY = Object.freeze(
    EQ_PRESET_LIST.reduce((acc, preset) => {
      acc[preset.key] = preset;
      return acc;
    }, {})
  );

  const EQPresets = Object.freeze({
    LIST: EQ_PRESET_LIST,

    getPreset(key) {
      return EQ_BY_KEY[key] || null;
    },

    presetIDForPreset(key) {
      const preset = EQ_BY_KEY[key];
      return preset ? preset.id : 0x00;
    },

    displayNameForPreset(key) {
      const preset = EQ_BY_KEY[key];
      return preset ? preset.name : 'Unknown';
    },

    tableDataForPreset(key) {
      const preset = EQ_BY_KEY[key];
      return preset ? new Uint8Array(preset.table) : null;
    },

    writeFrameForPreset(key) {
      const preset = EQ_BY_KEY[key];
      if (!preset || preset.id === 0x00 || preset.table.length !== CONSTANTS.EQ_TABLE_LENGTH) {
        return null;
      }
      const params = new Uint8Array(1 + CONSTANTS.EQ_TABLE_LENGTH);
      params[0] = preset.id;
      params.set(preset.table, 1);

      const frame = FrameCodec.encodeOpcode(CONSTANTS.OPCODE_MULTIEQ2, params);
      if (!frame || frame.length !== CONSTANTS.EQ_FRAME_LENGTH) {
        return null;
      }
      return frame;
    },
  });

  // ---------------------------------------------------------------------------
  // Touch Controls (A001/000D)
  // Strictly music-mode slots 0x01..0x06 and actions 0x00..0x06.
  // Explicitly omits 0x07, 0x0B, and unmapped slots 0x07..0x08.
  // ---------------------------------------------------------------------------
  const WRITABLE_SLOTS = Object.freeze([
    Object.freeze({ slot: 0x01, shortLabel: 'L1', name: 'Left Single Tap' }),
    Object.freeze({ slot: 0x02, shortLabel: 'R1', name: 'Right Single Tap' }),
    Object.freeze({ slot: 0x03, shortLabel: 'L2', name: 'Left Double Tap' }),
    Object.freeze({ slot: 0x04, shortLabel: 'R2', name: 'Right Double Tap' }),
    Object.freeze({ slot: 0x05, shortLabel: 'L3', name: 'Left Triple Tap' }),
    Object.freeze({ slot: 0x06, shortLabel: 'R3', name: 'Right Triple Tap' }),
  ]);

  const PICKER_ACTIONS = Object.freeze([
    Object.freeze({ action: 0x00, name: 'No action' }),
    Object.freeze({ action: 0x01, name: 'Play / Pause' }),
    Object.freeze({ action: 0x02, name: 'Previous track' }),
    Object.freeze({ action: 0x03, name: 'Next track' }),
    Object.freeze({ action: 0x04, name: 'Voice assistant' }),
    Object.freeze({ action: 0x05, name: 'Volume up' }),
    Object.freeze({ action: 0x06, name: 'Volume down' }),
  ]);

  const TouchControls = Object.freeze({
    WRITABLE_SLOTS,
    PICKER_ACTIONS,

    isWritableSlot(slot) {
      return Number.isInteger(slot) && slot >= 0x01 && slot <= 0x06;
    },

    isAllowedPickerAction(action) {
      return Number.isInteger(action) && action >= 0x00 && action <= 0x06;
    },

    displayNameForSlot(slot) {
      const found = WRITABLE_SLOTS.find((item) => item.slot === slot);
      return found ? found.name : `Slot 0x${hexByte(slot)}`;
    },

    displayNameForActionByte(actionByte) {
      const found = PICKER_ACTIONS.find((item) => item.action === actionByte);
      if (found) {
        return found.name;
      }
      if (actionByte === 0x07) {
        return 'Game mode (0x07)';
      }
      if (actionByte === 0x0b) {
        return 'ANC / 0x0B';
      }
      return `Unknown (0x${hexByte(actionByte)})`;
    },

    parseTouchControlMap(data) {
      const rawBytes = toUint8Array(data);
      const slotActions = new Map();
      const pairLimit = Math.floor(rawBytes.length / 2) * 2;
      for (let i = 0; i < pairLimit; i += 2) {
        const slot = rawBytes[i];
        const action = rawBytes[i + 1];
        if (TouchControls.isWritableSlot(slot)) {
          slotActions.set(slot, action);
        }
      }

      const hasActionForSlot = (slot) => slotActions.has(slot);
      const actionByteForSlot = (slot) => (slotActions.has(slot) ? slotActions.get(slot) : 0x00);
      const displayActionForSlot = (slot) =>
        hasActionForSlot(slot)
          ? TouchControls.displayNameForActionByte(actionByteForSlot(slot))
          : '--';

      const parts = [];
      for (const entry of WRITABLE_SLOTS) {
        if (hasActionForSlot(entry.slot)) {
          const action = actionByteForSlot(entry.slot);
          const name = TouchControls.displayNameForActionByte(action);
          parts.push(`${hexByte(entry.slot)}(${entry.shortLabel})=${name}(0x${hexByte(action)})`);
        } else {
          parts.push(`${hexByte(entry.slot)}(${entry.shortLabel})=missing`);
        }
      }

      if (rawBytes.length >= 2) {
        const extra = [];
        for (let i = 0; i < pairLimit; i += 2) {
          const slot = rawBytes[i];
          const action = rawBytes[i + 1];
          if (slot === 0x07 || slot === 0x08) {
            extra.push(`${hexByte(slot)}=0x${hexByte(action)}`);
          }
        }
        if (extra.length > 0) {
          parts.push(`unmapped:[${extra.join(', ')}]`);
        }
      }

      return {
        rawBytes,
        slotActions,
        hasActionForSlot,
        actionByteForSlot,
        displayActionForSlot,
        decodedLogSummary: parts.join(', '),
      };
    },

    writePayloadForSlot(slot, actionByte) {
      if (!TouchControls.isWritableSlot(slot) || !TouchControls.isAllowedPickerAction(actionByte)) {
        return null;
      }
      return new Uint8Array([slot & 0xff, actionByte & 0xff]);
    },

    restorePayloadsFromBackupData(backupData) {
      const bytes = toUint8Array(backupData);
      if (bytes.length < 2) {
        return [];
      }
      const map = TouchControls.parseTouchControlMap(bytes);
      const payloads = [];
      for (const entry of WRITABLE_SLOTS) {
        if (!map.hasActionForSlot(entry.slot)) {
          continue;
        }
        const actionByte = map.actionByteForSlot(entry.slot);
        // Restore uses the original backed-up byte for slots 0x01..0x06 directly.
        if (!TouchControls.isWritableSlot(entry.slot)) {
          continue;
        }
        payloads.push(new Uint8Array([entry.slot & 0xff, actionByte & 0xff]));
      }
      return payloads;
    },
  });

  // ---------------------------------------------------------------------------
  // Backup Store & Last-Sent EQ Persistence (localStorage / injectable storage)
  // ---------------------------------------------------------------------------
  function resolveStorage(storage) {
    if (storage) {
      return storage;
    }
    try {
      if (typeof root !== 'undefined' && root && root.localStorage) {
        return root.localStorage;
      }
    } catch (_) {
      return null;
    }
    return null;
  }

  class BackupStore {
    constructor(storage) {
      this.storage = resolveStorage(storage);
      this.data = this._load();
    }

    _load() {
      if (!this.storage) {
        return {};
      }
      try {
        const raw = this.storage.getItem(CONSTANTS.BACKUP_STORAGE_KEY);
        if (!raw) {
          return {};
        }
        const parsed = JSON.parse(raw);
        return parsed && typeof parsed === 'object' ? parsed : {};
      } catch (_) {
        return {};
      }
    }

    _persist() {
      if (!this.storage) {
        return;
      }
      try {
        this.storage.setItem(CONSTANTS.BACKUP_STORAGE_KEY, JSON.stringify(this.data));
      } catch (_) {
        // Ignore storage quota errors in private browsing.
      }
    }

    get savedEQData() {
      if (typeof this.data.eq000BHex !== 'string' || !this.data.eq000BHex) {
        return null;
      }
      const bytes = hexToBytes(this.data.eq000BHex);
      return bytes.length > 0 ? bytes : null;
    }

    get savedTouchData() {
      if (typeof this.data.touch000DHex !== 'string' || !this.data.touch000DHex) {
        return null;
      }
      const bytes = hexToBytes(this.data.touch000DHex);
      return bytes.length > 0 ? bytes : null;
    }

    get savedDeviceID() {
      return typeof this.data.deviceID === 'string' && this.data.deviceID ? this.data.deviceID : null;
    }

    get savedDeviceName() {
      return typeof this.data.deviceName === 'string' && this.data.deviceName ? this.data.deviceName : null;
    }

    get hasCompleteBackup() {
      return this.savedEQData !== null && this.savedTouchData !== null;
    }

    saveInitialEQDataIfNeeded(bytes, deviceMeta) {
      const arr = toUint8Array(bytes);
      if (arr.length === 0 || this.savedEQData !== null) {
        return false;
      }
      this.data.eq000BHex = bytesToHex(arr);
      this.data.eq000BLen = arr.length;
      this.data.eq000BTimestamp = new Date().toISOString();
      this._captureDeviceMeta(deviceMeta);
      this._persist();
      return true;
    }

    saveInitialTouchDataIfNeeded(bytes, deviceMeta) {
      const arr = toUint8Array(bytes);
      if (arr.length === 0 || this.savedTouchData !== null) {
        return false;
      }
      this.data.touch000DHex = bytesToHex(arr);
      this.data.touch000DLen = arr.length;
      this.data.touch000DTimestamp = new Date().toISOString();
      this._captureDeviceMeta(deviceMeta);
      this._persist();
      return true;
    }

    _captureDeviceMeta(deviceMeta) {
      if (!deviceMeta) {
        return;
      }
      if (deviceMeta.id && !this.savedDeviceID) {
        this.data.deviceID = String(deviceMeta.id);
      }
      if (deviceMeta.name && !this.savedDeviceName) {
        this.data.deviceName = String(deviceMeta.name);
      }
    }

    exportJSON() {
      const payload = {
        format: 'legacyqcy-backup-v1',
        deviceID: this.savedDeviceID || null,
        deviceName: this.savedDeviceName || null,
        eq000BTimestamp: this.data.eq000BTimestamp || null,
        eq000BLen: this.savedEQData ? this.savedEQData.length : 0,
        eq000BHex: this.data.eq000BHex || null,
        touch000DTimestamp: this.data.touch000DTimestamp || null,
        touch000DLen: this.savedTouchData ? this.savedTouchData.length : 0,
        touch000DHex: this.data.touch000DHex || null,
      };
      return JSON.stringify(payload, null, 2) + '\n';
    }

    exportText() {
      const eqData = this.savedEQData;
      const touchData = this.savedTouchData;
      const lines = [
        '# QCY MeloBuds Pro Initial Backup',
        `deviceID: ${this.savedDeviceID || '<unknown>'}`,
        `deviceName: ${this.savedDeviceName || '<unknown>'}`,
        `eq000B_timestamp: ${this.data.eq000BTimestamp || '--'}`,
        `eq000B_len: ${eqData ? eqData.length : 0}`,
        `eq000B_hex: ${eqData ? bytesToHex(eqData) : '--'}`,
        `touch000D_timestamp: ${this.data.touch000DTimestamp || '--'}`,
        `touch000D_len: ${touchData ? touchData.length : 0}`,
        `touch000D_hex: ${touchData ? bytesToHex(touchData) : '--'}`,
      ];
      return lines.join('\n') + '\n';
    }
  }

  class LastSentEQStore {
    constructor(storage) {
      this.storage = resolveStorage(storage);
    }

    load() {
      if (!this.storage) {
        return null;
      }
      try {
        const key = this.storage.getItem(CONSTANTS.LAST_SENT_EQ_STORAGE_KEY);
        return key && EQPresets.getPreset(key) ? key : null;
      } catch (_) {
        return null;
      }
    }

    save(presetKey) {
      if (!this.storage || !EQPresets.getPreset(presetKey)) {
        return;
      }
      try {
        this.storage.setItem(CONSTANTS.LAST_SENT_EQ_STORAGE_KEY, presetKey);
      } catch (_) {
        // Ignore storage errors.
      }
    }
  }

  const PICKER_MODE = Object.freeze({
    QCY_BLE: 'qcy-ble',
    NAME_PREFIX: 'name-prefix',
    ALL_DEVICES: 'all',
  });

  function buildRequestDeviceOptions(mode) {
    const selectedMode = mode || PICKER_MODE.QCY_BLE;
    if (selectedMode === PICKER_MODE.NAME_PREFIX) {
      return {
        filters: [{ namePrefix: 'QCY' }],
        optionalServices: [...CONSTANTS.OPTIONAL_SERVICES],
      };
    }
    if (selectedMode === PICKER_MODE.ALL_DEVICES) {
      return {
        acceptAllDevices: true,
        optionalServices: [...CONSTANTS.OPTIONAL_SERVICES],
      };
    }
    return {
      filters: [
        { manufacturerData: [{ companyIdentifier: CONSTANTS.MANUFACTURER_ID_PRIMARY }] },
        { manufacturerData: [{ companyIdentifier: CONSTANTS.MANUFACTURER_ID_ALTERNATE }] },
        { services: [CONSTANTS.SERVICE_PRIMARY] },
      ],
      optionalServices: [...CONSTANTS.OPTIONAL_SERVICES],
    };
  }

  const QCYProtocol = Object.freeze({
    CONSTANTS,
    PICKER_MODE,
    buildRequestDeviceOptions,
    toUint8Array,
    hexByte,
    bytesToHex,
    hexToBytes,
    formatUUID,
    uuidMatchesShortCode,
    formatCharProperties,
    FrameCodec,
    Models,
    EQPresets,
    TouchControls,
    BackupStore,
    LastSentEQStore,
  });

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = QCYProtocol;
  }
  if (root) {
    root.QCYProtocol = QCYProtocol;
  }
})(typeof window !== 'undefined' ? window : globalThis);
