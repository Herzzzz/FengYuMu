/* The game client is captured by the desktop app. Only one tooltip is sent here. */
let recognizer, currentLanguage;
async function openRecognizer(language) {
    const worker = await Tesseract.createWorker(language, 1, {
        workerPath: location.origin + '/worker.min.js',
        corePath: location.origin + '/tesseract-core-simd-lstm.wasm.js',
        langPath: location.origin, workerBlobURL: false, cacheMethod: 'none'
    });
    await worker.setParameters({ tessedit_pageseg_mode: '6' });
    return worker;
}
function bounds(box) {
    return { x: box.x0, y: box.y0, width: box.x1 - box.x0, height: box.y1 - box.y0 };
}
chrome.webview.addEventListener('message', async event => {
    const { id, image, lang } = event.data;
    try {
        const language = lang === 'kor' || lang === 'spa' ? lang + '+eng' : 'eng';
        if (!recognizer || language !== currentLanguage) {
            if (recognizer) await (await recognizer).terminate();
            currentLanguage = language;
            recognizer = openRecognizer(language);
        }
        const worker = await recognizer;
        const result = await worker.recognize(image, {}, { blocks: true });
        const lines = [];
        for (const block of result.data.blocks || []) for (const p of block.paragraphs) for (const line of p.lines) {
            const words = line.words.filter(w => w.text.trim() && w.bbox.x1 > w.bbox.x0 && w.bbox.y1 > w.bbox.y0)
                .map(w => ({ text: w.text.trim(), ...bounds(w.bbox) }));
            if (!words.length) continue;
            const x = Math.min(...words.map(w => w.x)), y = Math.min(...words.map(w => w.y));
            lines.push({ text: words.map(w => w.text).join(' '),
                confidence: line.confidence / 100, words, x, y, width: Math.max(...words.map(w => w.x + w.width)) - x,
                height: Math.max(...words.map(w => w.y + w.height)) - y });
        }
        chrome.webview.postMessage({ id, ok: true, lines });
    } catch (e) { chrome.webview.postMessage({ id, ok: false, reason: String(e) }); }
});
