import {useMemo, useState} from 'react';
import {
  Check,
  Copy,
  Download,
  FileCode2,
  FolderGit2,
  ShieldCheck,
  Terminal,
  Wrench,
} from 'lucide-react';
import {createZipBlob} from './zipBuilder';

import slnRaw from '../SimpleRecorder/SimpleRecorder.sln?raw';
import csprojRaw from '../SimpleRecorder/src/SimpleRecorder/SimpleRecorder.csproj?raw';
import manifestRaw from '../SimpleRecorder/src/SimpleRecorder/app.manifest?raw';
import appXamlRaw from '../SimpleRecorder/src/SimpleRecorder/App.xaml?raw';
import appCsRaw from '../SimpleRecorder/src/SimpleRecorder/App.xaml.cs?raw';
import mainXamlRaw from '../SimpleRecorder/src/SimpleRecorder/MainWindow.xaml?raw';
import mainCsRaw from '../SimpleRecorder/src/SimpleRecorder/MainWindow.xaml.cs?raw';
import stateRaw from '../SimpleRecorder/src/SimpleRecorder/Models/RecordingState.cs?raw';
import vmRaw from '../SimpleRecorder/src/SimpleRecorder/ViewModels/MainViewModel.cs?raw';
import d3dRaw from '../SimpleRecorder/src/SimpleRecorder/Helpers/D3D11Interop.cs?raw';
import mfRaw from '../SimpleRecorder/src/SimpleRecorder/Helpers/MfInterop.cs?raw';
import screenRaw from '../SimpleRecorder/src/SimpleRecorder/Services/ScreenCaptureService.cs?raw';
import audioRaw from '../SimpleRecorder/src/SimpleRecorder/Services/AudioCaptureService.cs?raw';
import mixerRaw from '../SimpleRecorder/src/SimpleRecorder/Services/AudioMixer.cs?raw';
import encoderRaw from '../SimpleRecorder/src/SimpleRecorder/Services/MediaFoundationEncoder.cs?raw';
import recRaw from '../SimpleRecorder/src/SimpleRecorder/Services/RecordingService.cs?raw';
import saveRaw from '../SimpleRecorder/src/SimpleRecorder/Services/FileSaveService.cs?raw';
import issRaw from '../SimpleRecorder/installer/SimpleRecorder.iss?raw';
import workflowRaw from '../SimpleRecorder/.github/workflows/build-windows.yml?raw';
import readmeRaw from '../SimpleRecorder/README.md?raw';

interface RepoFile {
  path: string;
  content: string;
}

const REPO_FILES: RepoFile[] = [
  {path: 'SimpleRecorder.sln', content: slnRaw},
  {path: 'src/SimpleRecorder/SimpleRecorder.csproj', content: csprojRaw},
  {path: 'src/SimpleRecorder/app.manifest', content: manifestRaw},
  {path: 'src/SimpleRecorder/App.xaml', content: appXamlRaw},
  {path: 'src/SimpleRecorder/App.xaml.cs', content: appCsRaw},
  {path: 'src/SimpleRecorder/MainWindow.xaml', content: mainXamlRaw},
  {path: 'src/SimpleRecorder/MainWindow.xaml.cs', content: mainCsRaw},
  {path: 'src/SimpleRecorder/Models/RecordingState.cs', content: stateRaw},
  {path: 'src/SimpleRecorder/ViewModels/MainViewModel.cs', content: vmRaw},
  {path: 'src/SimpleRecorder/Helpers/D3D11Interop.cs', content: d3dRaw},
  {path: 'src/SimpleRecorder/Helpers/MfInterop.cs', content: mfRaw},
  {path: 'src/SimpleRecorder/Services/ScreenCaptureService.cs', content: screenRaw},
  {path: 'src/SimpleRecorder/Services/AudioCaptureService.cs', content: audioRaw},
  {path: 'src/SimpleRecorder/Services/AudioMixer.cs', content: mixerRaw},
  {path: 'src/SimpleRecorder/Services/MediaFoundationEncoder.cs', content: encoderRaw},
  {path: 'src/SimpleRecorder/Services/RecordingService.cs', content: recRaw},
  {path: 'src/SimpleRecorder/Services/FileSaveService.cs', content: saveRaw},
  {path: 'installer/SimpleRecorder.iss', content: issRaw},
  {path: '.github/workflows/build-windows.yml', content: workflowRaw},
  {path: 'README.md', content: readmeRaw},
];

const AUDIT_FIXES = [
  'Fixed GitHub Actions error NU1101 by replacing non-existent Vortice.Windows with Vortice.Direct3D11 (3.8.3), Vortice.DXGI (3.8.3), and NAudio (2.2.1).',
  'Replaced Vortice.MediaFoundation dependency with self-contained Media Foundation COM interop (MfInterop.cs) using verified Windows SDK GUIDs and exact vtable order.',
  'Added missing SimpleRecorder.sln and aligned GitHub Actions workflow paths for both root-pushed and standalone repositories.',
  'Fixed AudioCaptureService & AudioMixer compilation (BufferedWaveProvider + MonoToStereoSampleProvider + WdlResamplingSampleProvider).',
  'Fixed Media Foundation AAC bitrate (24,000 bytes/sec = 192 kbps instead of invalid 192,000 bytes/sec) and IMFDXGIDeviceManager sharing.',
  'Fixed ScreenCaptureService WinRT-to-D3D11 extraction via IDirect3DDxgiInterfaceAccess, CPUAccessFlags = CpuAccessFlags.None, and explicit IGraphicsCaptureItem IID.',
  'Replaced hardcoded 1920x1080 with real primary monitor resolution (even-aligned for H.264) and dedicated GPU copy texture.',
  'Fixed Pause/Resume timer math bug and silent-audio timestamp drift so video & audio remain synchronized across pause cycles.',
  'Added async Stop & Save, settings lock during recording, System Audio ON / Microphone OFF defaults, native OpenFolderDialog, and safe OnClosing save.',
  'Isolated all screen capture, WASAPI audio, and Media Foundation COM calls onto MTA threads with a dedicated encoder worker (fixing RPC_E_WRONG_THREAD) and per-frame GPU texture handoff.',
  'Replaced wrong mfplat.dll MFCreateVideoSampleFromSurface P/Invoke with native mfplat.dll MFCreateDXGISurfaceBuffer + IMF2DBuffer length binding + MFCreateSample.',
  'Fixed IMFSinkWriter COM vtable order (placed Finalize at slot 11 before GetServiceForStream/GetStatistics, fixing E_INVALIDARG "The parameter is incorrect" on Stop & Save), added stride/monotonic timestamp guards, and ensured minimum sample safety for instant stops.',
];

export default function App() {
  const [selectedPath, setSelectedPath] = useState<string>(REPO_FILES[0].path);
  const [copied, setCopied] = useState(false);

  const selectedFile = useMemo(
    () => REPO_FILES.find((f) => f.path === selectedPath) ?? REPO_FILES[0],
    [selectedPath]
  );

  const handleDownloadZip = () => {
    const blob = createZipBlob(REPO_FILES);
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'SimpleRecorder-Source.zip';
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  };

  const handleCopy = async () => {
    await navigator.clipboard.writeText(selectedFile.content);
    setCopied(true);
    setTimeout(() => setCopied(false), 1800);
  };

  return (
    <div className="min-h-screen bg-[#0e1116] text-zinc-100">
      <div className="mx-auto max-w-6xl px-6 py-8">
        <header className="flex flex-col gap-4 border-b border-zinc-800 pb-6 md:flex-row md:items-center md:justify-between">
          <div>
            <div className="flex items-center gap-2.5 text-sm font-medium text-blue-400">
              <FolderGit2 className="h-4 w-4" />
              <span>Native Windows 10 C# / WPF Repository Kit</span>
            </div>
            <h1 className="mt-1 text-2xl font-semibold tracking-tight text-white">
              Simple Recorder — Repaired Source & Cloud Build Package
            </h1>
            <p className="mt-1 text-sm text-zinc-400">
              This page packages the native C# WPF codebase for GitHub Actions. Simple Recorder
              itself is a 100% offline Windows 10 desktop executable (not a web app).
            </p>
          </div>
          <button
            onClick={handleDownloadZip}
            className="inline-flex shrink-0 cursor-pointer items-center gap-2 rounded-lg bg-blue-600 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-blue-500"
          >
            <Download className="h-4 w-4" />
            Download SimpleRecorder-Source.zip
          </button>
        </header>

        <section className="mt-6 grid gap-4 md:grid-cols-2">
          <div className="rounded-xl border border-zinc-800 bg-[#151921] p-5">
            <div className="flex items-center gap-2 text-sm font-semibold text-white">
              <Wrench className="h-4 w-4 text-amber-400" />
              <span>Audit Fixes Applied ({AUDIT_FIXES.length})</span>
            </div>
            <ul className="mt-3 space-y-2 text-xs leading-relaxed text-zinc-300">
              {AUDIT_FIXES.map((fix) => (
                <li key={fix} className="flex items-start gap-2">
                  <span className="mt-1 h-1.5 w-1.5 shrink-0 rounded-full bg-emerald-400" />
                  <span>{fix}</span>
                </li>
              ))}
            </ul>
          </div>

          <div className="rounded-xl border border-zinc-800 bg-[#151921] p-5">
            <div className="flex items-center gap-2 text-sm font-semibold text-white">
              <Terminal className="h-4 w-4 text-blue-400" />
              <span>Cloud Build Steps (No Local Dev Tools)</span>
            </div>
            <ol className="mt-3 space-y-2 text-xs leading-relaxed text-zinc-300">
              <li>
                1. Click <strong>Download SimpleRecorder-Source.zip</strong> and extract it on your
                Windows 10 PC.
              </li>
              <li>
                2. On GitHub, create a public repository named <strong>simple-recorder</strong>{' '}
                (without a README).
              </li>
              <li>
                3. Upload the extracted files into the repository (preserving{' '}
                <code>.github/workflows/build-windows.yml</code>, <code>installer/</code>, and{' '}
                <code>src/</code>).
              </li>
              <li>
                4. Open <strong>Actions → Build Windows → Run workflow</strong> and wait ~3–5
                minutes.
              </li>
              <li>
                5. Download <strong>SimpleRecorder-Installer</strong> (
                <code>SimpleRecorder_Setup.exe</code>) and <strong>SimpleRecorder-Windows-x64</strong>{' '}
                (<code>SimpleRecorder_Portable.zip</code>) from Artifacts.
              </li>
            </ol>
            <div className="mt-4 flex items-center gap-2 rounded-lg border border-zinc-800 bg-[#0e1116] px-3 py-2 text-xs text-zinc-400">
              <ShieldCheck className="h-4 w-4 shrink-0 text-emerald-400" />
              <span>
                Static audit completed. Runtime compilation and playback verification run on{' '}
                <code>windows-latest</code> and your Windows 10 PC.
              </span>
            </div>
          </div>
        </section>

        <section className="mt-6 grid gap-4 lg:grid-cols-[280px_1fr]">
          <aside className="rounded-xl border border-zinc-800 bg-[#151921] p-3">
            <div className="px-2 pb-2 text-xs font-semibold uppercase tracking-wider text-zinc-400">
              Repository Files ({REPO_FILES.length})
            </div>
            <div className="max-h-[520px] space-y-0.5 overflow-y-auto">
              {REPO_FILES.map((file) => {
                const active = file.path === selectedFile.path;
                return (
                  <button
                    key={file.path}
                    onClick={() => setSelectedPath(file.path)}
                    className={`flex w-full cursor-pointer items-center gap-2 rounded-md px-2.5 py-1.5 text-left text-xs transition ${
                      active
                        ? 'bg-blue-600/20 font-medium text-blue-300'
                        : 'text-zinc-300 hover:bg-zinc-800/70'
                    }`}
                  >
                    <FileCode2 className="h-3.5 w-3.5 shrink-0 opacity-75" />
                    <span className="truncate">{file.path}</span>
                  </button>
                );
              })}
            </div>
          </aside>

          <div className="flex flex-col overflow-hidden rounded-xl border border-zinc-800 bg-[#151921]">
            <div className="flex items-center justify-between border-b border-zinc-800 px-4 py-2.5">
              <code className="text-xs font-medium text-zinc-200">{selectedFile.path}</code>
              <button
                onClick={handleCopy}
                className="inline-flex cursor-pointer items-center gap-1.5 rounded-md border border-zinc-700 bg-zinc-800 px-2.5 py-1 text-xs font-medium text-zinc-200 transition hover:bg-zinc-700"
              >
                {copied ? (
                  <>
                    <Check className="h-3.5 w-3.5 text-emerald-400" />
                    Copied
                  </>
                ) : (
                  <>
                    <Copy className="h-3.5 w-3.5" />
                    Copy
                  </>
                )}
              </button>
            </div>
            <pre className="max-h-[520px] overflow-auto p-4 font-mono text-xs leading-relaxed text-zinc-200">
              <code>{selectedFile.content}</code>
            </pre>
          </div>
        </section>
      </div>
    </div>
  );
}
