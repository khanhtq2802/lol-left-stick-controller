// node build.cjs          compiles the app to dist/app, with everything that goes in the package
// node build.cjs test     compiles and runs the tests
// node build.cjs release  makes the package for LOL Hub, dist/LOL-Left-Stick-Controller-<version>-hub.zip
const { execFileSync } = require('node:child_process');
const { createHash } = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');

const { version } = require('./package.json');
const { exe } = require('./hub-app.json');

// the official setup files, in the package so the app can install them
const DRIVERS = [
	{
		file: 'ViGEmBus_1.22.0_x64_x86_arm64.exe',
		url: 'https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe',
		sha256: '89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a'
	},
	{
		file: 'HidHide_1.5.230_x64.exe',
		url: 'https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe',
		sha256: 'f4bbbcb82e6258641b887c74bc81c4c5f66e4aa811808dfc304347687b7605f6'
	}
];

const at = (...parts) => path.join(__dirname, ...parts);
const DIST = at('dist');
const APP = at('dist', 'app');
const CSC = path.join(process.env.WINDIR, 'Microsoft.NET/Framework64/v4.0.30319/csc.exe');

/** Compiles with the C# compiler that comes with Windows */
function compile(out, sources, options) {
	execFileSync(
		CSC,
		[
			'/nologo',
			'/optimize',
			'/warnaserror',
			'/platform:x64',
			'/reference:System.Web.Extensions.dll',
			`/out:${out}`,
			...options,
			...sources
		],
		{ stdio: 'inherit' }
	);
}

const sources = fs
	.readdirSync(at('src'))
	.filter((file) => file.endsWith('.cs'))
	.map((file) => at('src', file));

async function fetchDriver({ file, url, sha256 }) {
	const target = at('vendor', file);
	const hash = (data) => createHash('sha256').update(data).digest('hex');
	if (fs.existsSync(target) && hash(fs.readFileSync(target)) === sha256) return;
	const response = await fetch(url);
	if (!response.ok) throw new Error(`${url}: ${response.status}`);
	const data = Buffer.from(await response.arrayBuffer());
	if (hash(data) !== sha256) throw new Error(`${file} is not the expected file`);
	fs.mkdirSync(at('vendor'), { recursive: true });
	fs.writeFileSync(target, data);
}

async function build() {
	await Promise.all(DRIVERS.map(fetchDriver));
	fs.rmSync(APP, { recursive: true, force: true });
	fs.mkdirSync(path.join(APP, 'drivers'), { recursive: true });
	const info = path.join(DIST, 'Version.cs');
	fs.writeFileSync(info, `[assembly: System.Reflection.AssemblyVersion("${version}.0")]\n`);
	compile(path.join(APP, exe), [...sources, info], [
		'/target:winexe',
		`/win32icon:${at('static', 'app.ico')}`,
		`/win32manifest:${at('src', 'app.manifest')}`
	]);
	for (const { file } of DRIVERS) fs.copyFileSync(at('vendor', file), path.join(APP, 'drivers', file));
	for (const file of ['hub-app.json', 'hub-icon.svg', 'LICENSE']) fs.copyFileSync(at(file), path.join(APP, file));
	fs.copyFileSync(at('static', 'ViGEmClient.dll'), path.join(APP, 'ViGEmClient.dll'));
	fs.cpSync(at('licenses'), path.join(APP, 'licenses'), { recursive: true });
}

function test() {
	const dir = path.join(DIST, 'test');
	fs.mkdirSync(dir, { recursive: true });
	fs.copyFileSync(at('static', 'ViGEmClient.dll'), path.join(dir, 'ViGEmClient.dll'));
	const out = path.join(dir, 'test.exe');
	compile(out, [...sources, at('test', 'EngineTest.cs')], ['/target:exe', '/main:LeftStick.EngineTest']);
	execFileSync(out, { stdio: 'inherit', cwd: dir, timeout: 60000 });
}

async function release() {
	await build();
	const zip = path.join(DIST, `LOL-Left-Stick-Controller-${version}-hub.zip`);
	fs.rmSync(zip, { force: true });
	const tar = path.join(process.env.WINDIR, 'System32', 'tar.exe');
	execFileSync(tar, ['-a', '-cf', zip, '-C', APP, ...fs.readdirSync(APP)], { stdio: 'inherit' });
	console.log(zip);
}

const task = { build, test, release }[process.argv[2] ?? 'build'];
Promise.resolve()
	.then(task)
	.catch((error) => {
		console.error(error.message);
		process.exitCode = 1;
	});
