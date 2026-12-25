// node tools/sounds-judge-test.mjs [work folder] : the sound check's arithmetic without Unity (Roslyn and .NET of the editor's own install). Last line "JUDGE TEST OK".
import fs from 'node:fs'; import path from 'node:path'; import os from 'node:os'; import { execFileSync } from 'node:child_process'; import { fileURLToPath } from 'node:url';
const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), WORK = process.argv[2] || path.join(os.tmpdir(), 'soundsjudge'), ED = 'C:/Program Files/Unity/Hub/Editor/6000.5.5f1/Editor/Data';
fs.mkdirSync(WORK, { recursive: true });
const dot = ED + '/NetCoreRuntime/dotnet.exe', sdk = path.join(ED, 'DotNetSdk/sdk'), csc = path.join(sdk, fs.readdirSync(sdk).find((d) => fs.existsSync(path.join(sdk, d, 'Roslyn/bincore/csc.dll'))), 'Roslyn/bincore/csc.dll');
const fx = path.join(ED, 'NetCoreRuntime/shared/Microsoft.NETCore.App'), v = fs.readdirSync(fx)[0], rt = path.join(fx, v);
const refs = fs.readdirSync(rt).filter((f) => /^(System|netstandard|mscorlib|Microsoft\.(CSharp|Win32))/.test(f) && f.endsWith('.dll') && !/Native/.test(f)).map((f) => '/r:' + path.join(rt, f));
execFileSync(dot, [csc, '/nologo', '/noconfig', '/nostdlib+', '/langversion:9.0', '/nowarn:1701,1702,8632', '/out:' + path.join(WORK, 'judge.dll'), ...refs, path.join(REPO, 'Assets/PSXRacing/Scripts/Dev/SoundsJudge.cs'), path.join(REPO, 'tools/sounds-judge-test.cs')], { stdio: 'inherit' });
fs.writeFileSync(path.join(WORK, 'judge.runtimeconfig.json'), JSON.stringify({ runtimeOptions: { framework: { name: 'Microsoft.NETCore.App', version: v } } }));
try { execFileSync(dot, [path.join(WORK, 'judge.dll'), path.join(WORK, 'table.html')], { stdio: 'inherit' }); } catch (e) { process.exit(1); }
