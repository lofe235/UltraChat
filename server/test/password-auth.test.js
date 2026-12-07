'use strict';

const { test, before, after } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { createApp } = require('../src/app');
const { TwoFactor } = require('../src/twofactor');

let app;
let base;
let dataDir;

before(async () => {
  dataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'onyx-auth-test-'));
  fs.writeFileSync(path.join(dataDir, 'admin-password.txt'), 'test-admin\n', 'utf8');
  const mailer = {
    enabled: true,
    fromEmail: 'test@onyx.local',
    ttlMinutes: 10,
    async sendCode() {},
  };
  app = createApp({
    dataDir,
    apkPath: path.join(dataDir, 'missing.apk'),
    mailer,
    exposeCode: true,
    authCooldownMs: 0,
    authMaxPerHour: 100,
  });
  const address = await app.listen(0, '127.0.0.1');
  base = `http://127.0.0.1:${address.port}`;
});

after(async () => {
  await app.close();
  fs.rmSync(dataDir, { recursive: true, force: true });
});

async function call(method, url, body, token) {
  const headers = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (token) headers.Authorization = `Bearer ${token}`;
  const response = await fetch(`${base}${url}`, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: response.status, data: await response.json() };
}

let counter = 0;
function freshEmail() {
  counter += 1;
  return `onyx-${Date.now()}-${counter}@example.test`;
}

async function register(email, password, nickname = 'Тест') {
  return call('POST', '/api/auth/register', { email, password, nickname });
}

test('регистрация с паролем: подтверждение почты, вход, профиль', async () => {
  const email = freshEmail();
  const password = 'Secret123';

  const registered = await register(email, password, 'Аня');
  assert.equal(registered.status, 200, JSON.stringify(registered.data));
  assert.equal(registered.data.requiresVerification, true);
  const code = registered.data.devCode;
  assert.match(String(code), /^\d{6}$/);

  const early = await call('POST', '/api/auth/login', { email, password });
  assert.equal(early.status, 403);
  assert.equal(early.data.error, 'email_not_verified');

  const wrong = await call('POST', '/api/auth/register/confirm', { email, code: '000000' });
  assert.notEqual(wrong.status, 200);

  const confirmed = await call('POST', '/api/auth/register/confirm', { email, code });
  assert.equal(confirmed.status, 200, JSON.stringify(confirmed.data));
  assert.ok(confirmed.data.token);
  assert.ok(confirmed.data.deviceId.startsWith('acct-'));
  assert.equal(confirmed.data.nickname, 'Аня');

  const login = await call('POST', '/api/auth/login', { email, password });
  assert.equal(login.status, 200, JSON.stringify(login.data));
  assert.ok(login.data.token);
  const token = login.data.token;

  const badLogin = await call('POST', '/api/auth/login', { email, password: 'Wrong1234' });
  assert.equal(badLogin.status, 401);
  assert.equal(badLogin.data.error, 'bad_credentials');

  const me = await call('GET', '/api/me', undefined, token);
  assert.equal(me.status, 200);
  assert.equal(me.data.nickname, 'Аня');
  assert.equal(me.data.theme, 'onyx');
  assert.equal(me.data.banner, 'amber');
  assert.equal(me.data.emailVerified, true);

  const patched = await call('PATCH', '/api/me', {
    nickname: 'Аня С.',
    theme: 'moss',
    banner: 'sunset',
    bio: 'Дизайн, кофе, тёмные темы',
    avatarId: 'sage',
  }, token);
  assert.equal(patched.status, 200, JSON.stringify(patched.data));
  assert.equal(patched.data.nickname, 'Аня С.');
  assert.equal(patched.data.theme, 'moss');
  assert.equal(patched.data.banner, 'sunset');
  assert.equal(patched.data.bio, 'Дизайн, кофе, тёмные темы');

  const meAgain = await call('GET', '/api/me', undefined, token);
  assert.equal(meAgain.data.theme, 'moss');
  assert.equal(meAgain.data.avatarId, 'sage');

  const duplicate = await register(email, password, 'Аня');
  assert.equal(duplicate.status, 409);
  assert.equal(duplicate.data.error, 'email_taken');
});

test('слабый пароль и повторная отправка кода', async () => {
  const email = freshEmail();
  const weak = await register(email, '1234');
  assert.equal(weak.status, 400);
  assert.equal(weak.data.error, 'password_too_short');

  const fine = await register(email, 'Secret123');
  assert.equal(fine.status, 200);
  const resend = await call('POST', '/api/auth/register/resend', { email });
  assert.equal(resend.status, 200, JSON.stringify(resend.data));
  assert.match(String(resend.data.devCode), /^\d{6}$/);

  const confirmed = await call('POST', '/api/auth/register/confirm', {
    email,
    code: resend.data.devCode,
  });
  assert.equal(confirmed.status, 200);

  const resendAfter = await call('POST', '/api/auth/register/resend', { email });
  assert.equal(resendAfter.status, 400);
  assert.equal(resendAfter.data.error, 'already_verified');
});

test('восстановление пароля по коду из почты', async () => {
  const email = freshEmail();
  const oldPassword = 'Secret123';
  const reg = await register(email, oldPassword);
  const confirmed = await call('POST', '/api/auth/register/confirm', {
    email,
    code: reg.data.devCode,
  });
  assert.equal(confirmed.status, 200);

  const requested = await call('POST', '/api/auth/request-code', { email });
  assert.equal(requested.status, 200, JSON.stringify(requested.data));
  const code = requested.data.devCode;
  assert.match(String(code), /^\d{6}$/);

  const reset = await call('POST', '/api/auth/reset-password', {
    email,
    code,
    password: 'NewSecret456',
  });
  assert.equal(reset.status, 200, JSON.stringify(reset.data));
  assert.ok(reset.data.token);

  const oldLogin = await call('POST', '/api/auth/login', { email, password: oldPassword });
  assert.equal(oldLogin.status, 401);

  const newLogin = await call('POST', '/api/auth/login', { email, password: 'NewSecret456' });
  assert.equal(newLogin.status, 200);
});

test('смена пароля из профиля', async () => {
  const email = freshEmail();
  const reg = await register(email, 'Secret123');
  const confirmed = await call('POST', '/api/auth/register/confirm', {
    email,
    code: reg.data.devCode,
  });
  const token = confirmed.data.token;

  const changed = await call('POST', '/api/auth/change-password', {
    currentPassword: 'Secret123',
    password: 'Another789',
  }, token);
  assert.equal(changed.status, 200, JSON.stringify(changed.data));
  assert.ok(changed.data.token);

  const login = await call('POST', '/api/auth/login', { email, password: 'Another789' });
  assert.equal(login.status, 200);
});

test('двухфакторная защита: подключение, вход по коду, коды восстановления, отключение', async () => {
  const tf = new TwoFactor({ dataDir, issuer: 'OnyxChat' });
  const email = freshEmail();
  const password = 'Secret123';
  const reg = await register(email, password, '2FA');
  const confirmed = await call('POST', '/api/auth/register/confirm', {
    email,
    code: reg.data.devCode,
  });
  assert.equal(confirmed.status, 200, JSON.stringify(confirmed.data));
  const token = confirmed.data.token;

  const setup = await call('POST', '/api/auth/2fa/setup', {}, token);
  assert.equal(setup.status, 200, JSON.stringify(setup.data));
  assert.ok(setup.data.secret);
  assert.match(String(setup.data.otpauthUrl), /^otpauth:\/\/totp\//);

  const enableCode = tf.codeNow(setup.data.secret);
  const enabled = await call('POST', '/api/auth/2fa/enable', { code: enableCode }, token);
  assert.equal(enabled.status, 200, JSON.stringify(enabled.data));
  assert.equal(enabled.data.twoFactorEnabled, true);
  assert.equal(enabled.data.recoveryCodes.length, 10);

  const login = await call('POST', '/api/auth/login', { email, password });
  assert.equal(login.status, 200, JSON.stringify(login.data));
  assert.equal(login.data.twoFactorRequired, true);
  assert.ok(login.data.ticket);
  assert.equal(login.data.token, undefined, 'без второго фактора токен не выдаётся');

  const wrong = await call('POST', '/api/auth/login/2fa', {
    ticket: login.data.ticket,
    code: '000000',
  });
  assert.equal(wrong.status, 400);
  assert.equal(wrong.data.error, 'invalid_code');

  const step = Math.floor(Date.now() / 30_000) + 1;
  const nextCode = tf.codeForCounter(setup.data.secret, step);
  const second = await call('POST', '/api/auth/login/2fa', {
    ticket: login.data.ticket,
    code: nextCode,
  });
  assert.equal(second.status, 200, JSON.stringify(second.data));
  assert.ok(second.data.token);

  const again = await call('POST', '/api/auth/login', { email, password });
  const recovery = await call('POST', '/api/auth/login/2fa', {
    ticket: again.data.ticket,
    code: enabled.data.recoveryCodes[0],
  });
  assert.equal(recovery.status, 200, JSON.stringify(recovery.data));
  assert.ok(recovery.data.token);

  const reuse = await call('POST', '/api/auth/login', { email, password });
  const reusedRecovery = await call('POST', '/api/auth/login/2fa', {
    ticket: reuse.data.ticket,
    code: enabled.data.recoveryCodes[0],
  });
  assert.equal(reusedRecovery.status, 400);
  assert.equal(reusedRecovery.data.error, 'invalid_code');

  const disableCode = tf.codeForCounter(setup.data.secret, step);
  const disabled = await call('POST', '/api/auth/2fa/disable', {
    password,
    code: disableCode,
  }, recovery.data.token);
  assert.equal(disabled.status, 200, JSON.stringify(disabled.data));
  assert.equal(disabled.data.twoFactorEnabled, false);

  const plain = await call('POST', '/api/auth/login', { email, password });
  assert.equal(plain.status, 200, JSON.stringify(plain.data));
  assert.ok(plain.data.token);
  assert.equal(plain.data.twoFactorRequired, undefined);
});
