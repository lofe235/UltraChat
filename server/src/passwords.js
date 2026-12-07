'use strict';

const crypto = require('node:crypto');

const SALT_BYTES = 16;
const KEY_BYTES = 64;
const VERSION = 's1';
const MIN_PASSWORD = 8;
const MAX_PASSWORD = 128;

function validatePassword(raw) {
  const password = typeof raw === 'string' ? raw : '';
  if (password.length < MIN_PASSWORD) {
    return { ok: false, error: 'password_too_short' };
  }
  if (password.length > MAX_PASSWORD) {
    return { ok: false, error: 'password_too_long' };
  }
  if (!/\p{L}/u.test(password)) {
    return { ok: false, error: 'password_weak' };
  }
  if (!/\d/.test(password)) {
    return { ok: false, error: 'password_weak' };
  }
  return { ok: true };
}

function hashPassword(password) {
  const salt = crypto.randomBytes(SALT_BYTES);
  const key = crypto.scryptSync(String(password), salt, KEY_BYTES);
  return [VERSION, salt.toString('base64'), key.toString('base64')].join('$');
}

function verifyPassword(password, stored) {
  try {
    const parts = String(stored || '').split('$');
    if (parts.length !== 3 || parts[0] !== VERSION) return false;
    const salt = Buffer.from(parts[1], 'base64');
    const expected = Buffer.from(parts[2], 'base64');
    if (expected.length !== KEY_BYTES) return false;
    const key = crypto.scryptSync(String(password), salt, expected.length);
    return crypto.timingSafeEqual(key, expected);
  } catch {
    return false;
  }
}

module.exports = {
  validatePassword,
  hashPassword,
  verifyPassword,
  MIN_PASSWORD,
  MAX_PASSWORD,
};
