// Подписывает APK ключом ROSHIQ прямо на этом компьютере (APK Signature Scheme v2, для Android 8 и новее).
// Ключ создаётся один раз и никуда не отправляется. node android-sign.mjs вход.apk выход.apk папка-ключа путь-к-openssl
import { createHash, createPrivateKey, createPublicKey, generateKeyPairSync, sign, verify, X509Certificate } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const [src, out, dir, openssl] = process.argv.slice(2);
const keyFile = join(dir, 'roshiq-android.key'), certFile = join(dir, 'roshiq-android.crt');
if (existsSync(keyFile) !== existsSync(certFile)) throw Error('В папке ключа не хватает файла. Новый ключ не создаю, чтобы не потерять старый.');
if (!existsSync(keyFile)) {
  mkdirSync(dir, { recursive: true });
  const { privateKey } = generateKeyPairSync('rsa', { modulusLength: 4096 });
  writeFileSync(keyFile, privateKey.export({ type: 'pkcs8', format: 'pem' }), { flag: 'wx', mode: 0o600 });
  execFileSync(openssl, ['req', '-x509', '-new', '-sha256', '-days', '10950', '-subj', '/CN=ROSHIQ', '-key', keyFile, '-out', certFile], { stdio: ['ignore', 'ignore', 'pipe'] });
  writeFileSync(join(dir, 'ПРОЧТИ.txt'), '\ufeffЭто ключ подписи приложения ROSHIQ для Android.\r\nСкопируйте всю папку на флешку. Без ключа нельзя выпускать обновления.\r\nНикому его не отправляйте: с ним можно выпустить приложение от вашего имени.\r\n');
  console.log('KEY created');
} else console.log('KEY exists');

const key = createPrivateKey(readFileSync(keyFile)), cert = new X509Certificate(readFileSync(certFile));
if (!cert.checkPrivateKey(key)) throw Error('Ключ и сертификат не подходят друг к другу');
const apk = readFileSync(src);

let e = apk.length - 22;
while (e >= 0 && !(apk.readUInt32LE(e) === 0x06054b50 && apk.readUInt16LE(e + 20) === apk.length - e - 22)) e--;
if (e < 0) throw Error('Это не APK');
const cd = apk.readUInt32LE(e + 16);
if (cd + apk.readUInt32LE(e + 12) !== e) throw Error('Неожиданное устройство файла');
if (apk.subarray(cd - 16, cd).toString('latin1') === 'APK Sig Block 42') throw Error('Файл уже подписан');

const u32 = n => { const b = Buffer.alloc(4); b.writeUInt32LE(n); return b; }, u64 = n => { const b = Buffer.alloc(8); b.writeBigUInt64LE(BigInt(n)); return b; };
const lp = (...x) => { const b = Buffer.concat(x); return Buffer.concat([u32(b.length), b]); };
const sha = (...x) => { const h = createHash('sha256'); for (const b of x) h.update(b); return h.digest(); };
const chunks = [];
for (const part of [apk.subarray(0, cd), apk.subarray(cd, e), apk.subarray(e)])
  for (let i = 0; i < part.length; i += 1048576) { const c = part.subarray(i, i + 1048576); chunks.push(sha(Buffer.from([0xa5]), u32(c.length), c)); }
const digest = sha(Buffer.from([0x5a]), u32(chunks.length), ...chunks);

const ALG = u32(0x0103);   // RSA PKCS#1 v1.5, SHA-256
const data = Buffer.concat([lp(lp(ALG, lp(digest))), lp(lp(cert.raw)), lp()]);
const sig = sign('sha256', data, key), pub = createPublicKey(key);
if (!verify('sha256', data, pub, sig)) throw Error('Подпись не сошлась');
const value = lp(lp(lp(data), lp(lp(ALG, lp(sig))), lp(pub.export({ type: 'spki', format: 'der' }))));
const pair = Buffer.concat([u64(value.length + 4), u32(0x7109871a), value]);
const size = u64(pair.length + 24), block = Buffer.concat([size, pair, size, Buffer.from('APK Sig Block 42', 'latin1')]);
const end = Buffer.from(apk.subarray(e)); end.writeUInt32LE(cd + block.length, 16);
writeFileSync(out, Buffer.concat([apk.subarray(0, cd), block, apk.subarray(cd, e), end]));
console.log('SIGNED', out);
console.log('CERT SHA256', cert.fingerprint256);
console.log('FILE SHA256', sha(readFileSync(out)).toString('hex'));
