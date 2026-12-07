'use strict';

const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');

const BASE32 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
const RECOVERY_ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
const DIGITS = 6;
const PERIOD_SECONDS = 30;

function base32Encode(buffer) {
  let bits = 0;
  let value = 0;
  let output = '';
  for (const byte of buffer) {
    value = (value << 8) | byte;
    bits += 8;
    while (bits >= 5) {
      output += BASE32[(value >>> (bits - 5)) & 31];
      bits -= 5;
    }
  }
  if (bits > 0) output += BASE32[(value << (5 - bits)) & 31];
  return output;
}

function base32Decode(input) {
  const clean = String(input || '').toUpperCase().replace(/[^A-Z2-7]/g, '');
  let bits = 0;
  let value = 0;
  const output = [];
  for (const char of clean) {
    const index = BASE32.indexOf(char);
    if (index < 0) continue;
    value = (value << 5) | index;
    bits += 5;
    if (bits >= 8) {
      output.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }
  return Buffer.from(output);
}

function sameText(a, b) {
  const left = Buffer.from(String(a));
  const right = Buffer.from(String(b));
  return left.length === right.length && crypto.timingSafeEqual(left, right);
}

/**
 * TOTP + коды восстановления + шифрование секретов на диске.
 * Секрет TOTP лежит в базе только в зашифрованном виде (AES-256-GCM),
 * ключ — отдельный файл data/totp-key.txt.
 */
class TwoFactor {
  constructor(options = {}) {
    this.dataDir = options.dataDir;
    this.issuer = options.issuer || 'OnyxChat';
    this.key = this.loadKey();
  }

  loadKey() {
    const file = path.join(this.dataDir, 'totp-key.txt');
    try {
      const raw = fs.readFileSync(file, 'utf8').trim();
      const key = Buffer.from(raw, 'base64');
      if (key.length === 32) return key;
    } catch {
      /* файла ещё нет */
    }
    const key = crypto.randomBytes(32);
    try {
      fs.mkdirSync(this.dataDir, { recursive: true });
      fs.writeFileSync(file, `${key.toString('base64')}\n`, { encoding: 'utf8', mode: 0o600 });
    } catch {
      /* без файла ключ останется в памяти */
    }
    return key;
  }

  generateSecret() {
    return base32Encode(crypto.randomBytes(20));
  }

  otpauthUri(secret, account) {
    const label = encodeURIComponent(`${this.issuer}:${account || 'account'}`);
    const params = new URLSearchParams({
      secret,
      issuer: this.issuer,
      algorithm: 'SHA1',
      digits: String(DIGITS),
      period: String(PERIOD_SECONDS),
    });
    return `otpauth://totp/${label}?${params.toString()}`;
  }

  codeForCounter(secret, counter) {
    const key = base32Decode(secret);
    if (key.length === 0) return '';
    const buffer = Buffer.alloc(8);
    buffer.writeBigUInt64BE(BigInt(counter));
    const hmac = crypto.createHmac('sha1', key).update(buffer).digest();
    const offset = hmac[hmac.length - 1] & 0x0f;
    const binary =
      ((hmac[offset] & 0x7f) << 24) |
      ((hmac[offset + 1] & 0xff) << 16) |
      ((hmac[offset + 2] & 0xff) << 8) |
      (hmac[offset + 3] & 0xff);
    return String(binary % 10 ** DIGITS).padStart(DIGITS, '0');
  }

  codeNow(secret, now = Date.now()) {
    return this.codeForCounter(secret, Math.floor(now / (PERIOD_SECONDS * 1000)));
  }

  /** Проверяет код с допуском ±1 шаг (часовые пояса/дрейф). */
  verify(secret, code, options = {}) {
    if (!secret) return { ok: false };
    const digits = String(code || '').replace(/\D/g, '');
    if (digits.length !== DIGITS) return { ok: false };
    const window = Number.isInteger(options.window) ? options.window : 1;
    const now = options.now || Date.now();
    const step = Math.floor(now / (PERIOD_SECONDS * 1000));
    for (let offset = -window; offset <= window; offset += 1) {
      if (sameText(this.codeForCounter(secret, step + offset), digits)) {
        return { ok: true, step: step + offset };
      }
    }
    return { ok: false };
  }

  generateRecoveryCodes(count = 10) {
    const plain = [];
    const hashes = [];
    for (let i = 0; i < count; i += 1) {
      let code = '';
      for (let j = 0; j < 8; j += 1) {
        code += RECOVERY_ALPHABET[crypto.randomInt(0, RECOVERY_ALPHABET.length)];
      }
      plain.push(`${code.slice(0, 4)}-${code.slice(4)}`);
      hashes.push(this.hashRecovery(code));
    }
    return { plain, hashes };
  }

  hashRecovery(code) {
    const normalized = String(code || '').toUpperCase().replace(/[^A-Z0-9]/g, '');
    return crypto.createHmac('sha256', this.key).update(`recovery:${normalized}`).digest('hex');
  }

  /** Индекс совпавшего кода восстановления или -1. */
  recoveryIndex(code, hashes) {
    const hash = this.hashRecovery(code);
    if (!Array.isArray(hashes)) return -1;
    for (let i = 0; i < hashes.length; i += 1) {
      const expected = String(hashes[i] || '');
      if (expected.length === hash.length && sameText(expected, hash)) return i;
    }
    return -1;
  }

  encrypt(secret) {
    const iv = crypto.randomBytes(12);
    const cipher = crypto.createCipheriv('aes-256-gcm', this.key, iv);
    const data = Buffer.concat([cipher.update(String(secret), 'utf8'), cipher.final()]);
    const tag = cipher.getAuthTag();
    return ['v1', iv.toString('base64'), tag.toString('base64'), data.toString('base64')].join('.');
  }

  decrypt(payload) {
    const parts = String(payload || '').split('.');
    if (parts.length !== 4 || parts[0] !== 'v1') return '';
    try {
      const decipher = crypto.createDecipheriv('aes-256-gcm', this.key, Buffer.from(parts[1], 'base64'));
      decipher.setAuthTag(Buffer.from(parts[2], 'base64'));
      const data = Buffer.concat([decipher.update(Buffer.from(parts[3], 'base64')), decipher.final()]);
      return data.toString('utf8');
    } catch {
      return '';
    }
  }
}

module.exports = {
  TwoFactor,
  base32Encode,
  base32Decode,
  DIGITS,
  PERIOD_SECONDS,
};
