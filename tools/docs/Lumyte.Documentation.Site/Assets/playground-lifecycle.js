// Keep a poster distinct from a live surface, including after a failed interaction.
export function applyPreviewState(ui, state, error) {
    const labels = {
        idle: '静止画 · タップして起動',
        starting: '起動中…',
        running: '操作中',
        unsupported: '静止画 · WebGPUを利用できません',
        'failed-startup': '起動を再試行',
        'failed-operation': 'プレビューを再開',
    };
    if (!(state in labels)) throw new Error('Unknown preview state: ' + state);
    ui.stage.dataset.previewState = state;
    ui.start.hidden = state === 'running';
    ui.start.disabled = state === 'unsupported';
    ui.canvas.hidden = state !== 'running';
    ui.live.hidden = state !== 'running';
    ui.label.textContent = labels[state];
    if (state === 'unsupported') {
        ui.status.textContent = 'WebGPUを利用できないため静止画を表示しています。操作はできませんが、コードのみ編集できます。';
    } else if (state.startsWith('failed-')) {
        const detail = String(error?.message ?? error ?? '詳細不明').slice(0, 300);
        ui.status.textContent = (state === 'failed-operation' ? '操作中にエラーが発生しました。' : 'プレビューを起動できませんでした。')
            + detail + '（画像をタップすると再試行します）';
    } else {
        ui.status.textContent = state === 'starting' ? 'プレビューを準備しています…' : '';
    }
}
