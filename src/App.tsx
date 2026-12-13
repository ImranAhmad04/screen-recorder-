import {useMemo, useState} from 'react';
import {Check, Copy, Download} from 'lucide-react';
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
  'Replaced Vortice.Windows (NU1101) with Vortice.Direct3D11 3.8.3, Vortice.DXGI 3.8.3, and NAudio 2.2.1.',
  'Implemented self-contained Media Foundation COM interop (MfInterop.cs) using verified Windows SDK GUIDs.',
  'Added SimpleRecorder.sln and aligned GitHub Actions workflow paths for Windows runner builds.',
  'Corrected AudioCaptureService and AudioMixer resampling (MonoToStereoSampleProvider and WdlResamplingSampleProvider).',
  'Configured AAC encoder bitrate at 24,000 bytes/sec (192 kbps) alongside IMFDXGIDeviceManager device sharing.',
  'Extracted Direct3D11 textures via IDirect3DDxgiInterfaceAccess with CPUAccessFlags.None and OS-guarded cursor capture.',
  'Bound video dimensions dynamically to the primary display (even-aligned for H.264) using dedicated GPU texture copies.',
  'Synchronized pause/resume elapsed timer offsets and audio frame timestamps across pause cycles.',
  'Isolated capture, WASAPI audio, and Media Foundation encoding onto MTA threads with a dedicated encoder worker.',
  'Replaced MFCreateVideoSampleFromSurface with native mfplat.dll MFCreateDXGISurfaceBuffer, IMF2DBuffer, and MFCreateSample.',
  'Corrected IMFSinkWriter COM vtable layout (Finalize before GetServiceForStream and GetStatistics), resolving E_INVALIDARG on Save.',
  'Updated the Windows desktop application UI to match the requested dark-navy corporate window design with custom chrome, camera ring emblem, pill controls, and 2-column Settings card.',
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
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-6xl items-center justify-between gap-8 px-6 py-4">
          <a
            href="#top"
            className="shrink-0 whitespace-nowrap text-base font-bold tracking-tight text-slate-900"
          >
            Simple Recorder
          </a>

          <nav className="hidden items-center gap-6 text-sm font-medium text-slate-600 md:flex">
            <a
              href="#build-steps"
              className="shrink-0 whitespace-nowrap transition-colors hover:text-slate-900"
            >
              Build Steps
            </a>
            <a
              href="#release-notes"
              className="shrink-0 whitespace-nowrap transition-colors hover:text-slate-900"
            >
              Release Notes
            </a>
            <a
              href="#repository"
              className="shrink-0 whitespace-nowrap transition-colors hover:text-slate-900"
            >
              Repository
            </a>
          </nav>

          <button
            onClick={handleDownloadZip}
            className="inline-flex shrink-0 cursor-pointer items-center gap-2 whitespace-nowrap rounded-md bg-blue-700 px-4 py-2 text-xs font-semibold text-white transition-colors hover:bg-blue-800"
          >
            <Download className="h-3.5 w-3.5" />
            Download Source ZIP
          </button>
        </div>
      </header>

      <main id="top" className="mx-auto max-w-6xl px-6 py-10">
        <section className="border-b border-slate-200 pb-8">
          <p className="text-xs font-medium text-slate-500">
            Windows 10 (x64) · .NET 8 WPF · Media Foundation H.264 / AAC
          </p>
          <h1 className="mt-2 max-w-2xl text-3xl font-bold tracking-tight text-slate-900">
            Native Desktop Screen Recorder Source Distribution
          </h1>
          <p className="mt-2 max-w-2xl text-sm leading-relaxed text-slate-600">
            Complete C# and WPF project source formatted for automated GitHub Actions compilation
            into an offline Windows installer and portable executable.
          </p>
        </section>

        <section
          id="build-steps"
          className="grid gap-8 border-b border-slate-200 py-8 md:grid-cols-2"
        >
          <div>
            <h2 className="text-base font-semibold text-slate-900">Cloud Build Procedure</h2>
            <ol className="mt-4 space-y-2.5 text-sm leading-relaxed text-slate-600">
              <li className="tabular-nums">
                01. Download and extract <code className="text-xs text-slate-800">SimpleRecorder-Source.zip</code> locally.
              </li>
              <li className="tabular-nums">
                02. Upload the extracted files to your GitHub repository (<code className="text-xs text-slate-800">main</code> branch), preserving <code className="text-xs text-slate-800">.github/workflows/build-windows.yml</code>.
              </li>
              <li className="tabular-nums">
                03. Open <strong>Actions → Build Windows → Run workflow</strong> on GitHub.
              </li>
              <li className="tabular-nums">
                04. Download <code className="text-xs text-slate-800">SimpleRecorder_Setup.exe</code> or <code className="text-xs text-slate-800">SimpleRecorder_Portable.zip</code> from the completed run artifacts.
              </li>
            </ol>
          </div>

          <div id="release-notes">
            <h2 className="text-base font-semibold text-slate-900">
              Engineering Audit Log ({AUDIT_FIXES.length})
            </h2>
            <ul className="mt-4 max-h-64 space-y-2 overflow-y-auto pr-2 text-xs leading-relaxed text-slate-600">
              {AUDIT_FIXES.map((fix, idx) => (
                <li key={fix} className="flex items-start gap-2.5">
                  <span className="shrink-0 font-mono text-slate-400 tabular-nums">
                    {String(idx + 1).padStart(2, '0')}.
                  </span>
                  <span>{fix}</span>
                </li>
              ))}
            </ul>
          </div>
        </section>

        <section id="repository" className="pt-8">
          <div className="mb-4 flex items-center justify-between">
            <h2 className="text-base font-semibold text-slate-900">
              Repository Files ({REPO_FILES.length})
            </h2>
            <span className="text-xs text-slate-500 tabular-nums">
              Selected: {selectedFile.path}
            </span>
          </div>

          <div className="grid overflow-hidden rounded-lg border border-slate-200 bg-white lg:grid-cols-[280px_1fr]">
            <aside className="border-b border-slate-200 bg-slate-50/70 p-2 lg:border-r lg:border-b-0">
              <div className="max-h-[520px] space-y-0.5 overflow-y-auto">
                {REPO_FILES.map((file) => {
                  const active = file.path === selectedFile.path;
                  return (
                    <button
                      key={file.path}
                      onClick={() => setSelectedPath(file.path)}
                      className={`block w-full cursor-pointer truncate rounded px-2.5 py-1.5 text-left text-xs transition-colors ${
                        active
                          ? 'bg-slate-900 font-medium text-white'
                          : 'text-slate-700 hover:bg-slate-200/70'
                      }`}
                    >
                      {file.path}
                    </button>
                  );
                })}
              </div>
            </aside>

            <div className="flex min-w-0 flex-col bg-white">
              <div className="flex items-center justify-between border-b border-slate-200 px-4 py-2.5">
                <code className="truncate text-xs font-medium text-slate-700">
                  {selectedFile.path}
                </code>
                <button
                  onClick={handleCopy}
                  className="inline-flex shrink-0 cursor-pointer items-center gap-1.5 whitespace-nowrap rounded border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 transition-colors hover:bg-slate-50"
                >
                  {copied ? (
                    <>
                      <Check className="h-3.5 w-3.5 text-emerald-600" />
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
              <pre className="max-h-[520px] overflow-auto bg-slate-950 p-4 text-xs leading-relaxed text-slate-100">
                <code>{selectedFile.content}</code>
              </pre>
            </div>
          </div>
        </section>
      </main>
    </div>
  );
}
