globalThis.lumyteDocumentationKey = new URLSearchParams(location.search).get("example") ?? "features/ui/application-browser.md#workflow";
import { dotnet } from "../../_framework/dotnet.js";
globalThis.lumyteApplicationFinished = false;
try {
    const runtime = await dotnet.create();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    globalThis.lumyteApplicationProbe = exports.Lumyte.UI.Application.Browser.Sample.BrowserProbe;
    if (globalThis.__lumyteCaptureDiagnosticsRequested === true) globalThis.lumyteApplicationProbe.EnableCaptureDiagnostics(payload => globalThis.__lumyteCaptureDiagnosticEvent(payload));
    const settings = new URLSearchParams(location.search).has('settings');
    if (settings) {
        document.title = 'Lumyte UI：通知と音量の設定';
        document.querySelector('p').textContent = '通知や音量を変更し、「確認へ」→「保存」と進みます。「取り消す」で保存した値に戻り、「終了」で停止します。';
    }
    await runtime.runMain(runtime.getConfig().mainAssemblyName, settings ? ['--settings'] : []);
    globalThis.lumyteApplicationFinished = true;
    document.querySelector('p').textContent = '終了しました。再読み込みすると最初から試せます。';
} catch (error) {
    globalThis.lumyteApplicationError = String(error);
    document.querySelector('p').textContent = String(error);
    console.error(error);
}
