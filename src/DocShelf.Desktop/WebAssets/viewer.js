(() => {
    "use strict";

    const readingPane = document.querySelector("main");
    const sourcePane = document.getElementById("source-pane");
    const { page: pageId, prefix: pagePrefix } = document.body.dataset;
    const scriptNonce = document.currentScript.nonce;
    const headings = Array.from(readingPane.querySelectorAll(":is(h1, h2, h3, h4, h5, h6)[id]"));
    const sourceHeadings = Array.from(sourcePane.querySelectorAll("[data-source-anchor]"));
    const showsSource = document.body.dataset.mode === "source";
    const showsReading = !showsSource;
    const headingThreshold = 24;
    const position = JSON.parse(document.body.dataset.position);
    const appearance = JSON.parse(document.body.dataset.appearance);
    const ui = JSON.parse(document.body.dataset.uiText);
    let imageSources;
    let mermaidLoad;
    let finishMermaidLoad;
    let scrollFrame = 0;
    let ready = false;
    let documentExportId = null;
    let printRoot = null;
    let printStyle = null;
    let requestedHeading = null;
    let requestedSourceHeading = null;

    function post(message) {
        window.invokeCSharpAction?.(JSON.stringify({ ...message, page: pageId }));
    }

    function getHeadingTop(heading) {
        return heading.getBoundingClientRect().top;
    }

    function getSourceHeadingTop(heading) {
        return getHeadingTop(heading) - getHeadingTop(sourcePane);
    }

    function getCurrentHeading(items, requested, getTop) {
        if (requested) {
            return requested.heading;
        }

        let current = null;
        for (const heading of items) {
            if (getTop(heading) > headingThreshold) {
                break;
            }
            current = heading;
        }
        return current;
    }

    function getReadingPosition() {
        const scrollY = window.scrollY;
        const sourceScrollY = sourcePane.scrollTop;
        if (requestedHeading?.scrollY !== scrollY) {
            requestedHeading = null;
        }
        if (requestedSourceHeading?.scrollY !== sourceScrollY) {
            requestedSourceHeading = null;
        }

        const heading = showsReading ? getCurrentHeading(headings, requestedHeading, getHeadingTop) : null;
        const sourceHeading = showsSource ? getCurrentHeading(sourceHeadings, requestedSourceHeading, getSourceHeadingTop) : null;
        return {
            Anchor: showsReading ? (heading?.id ?? null) : position.Anchor,
            Offset: showsReading ? (heading ? -getHeadingTop(heading) : 0) : position.Offset,
            ScrollY: showsReading ? scrollY : position.ScrollY,
            SourceAnchor: showsSource ? (sourceHeading?.dataset.sourceAnchor ?? null) : position.SourceAnchor,
            SourceOffset: showsSource ? (sourceHeading ? -getSourceHeadingTop(sourceHeading) : 0) : position.SourceOffset,
            SourceScrollY: showsSource ? sourceScrollY : position.SourceScrollY,
            SourceScrollX: showsSource ? sourcePane.scrollLeft : position.SourceScrollX,
            SourceIsActive: showsSource
        };
    }

    function publishPosition() {
        if (ready && !scrollFrame) {
            scrollFrame = window.requestAnimationFrame(() => {
                scrollFrame = 0;
                post({ type: "position", position: getReadingPosition(), pixelRatio: window.devicePixelRatio });
            });
        }
    }

    function jumpToHeading(anchor) {
        const readingHeading = headings.find(item => item.id === anchor);
        if (showsReading) {
            if (readingHeading) {
                readingHeading.scrollIntoView({ block: "start" });
                requestedHeading = { heading: readingHeading, scrollY: window.scrollY };
            } else if (!anchor) {
                requestedHeading = null;
                window.scrollTo(0, 0);
            }
        } else {
            position.Anchor = anchor || null;
            position.Offset = 0;
            position.ScrollY = 0;
        }

        if (showsSource) {
            const heading = sourceHeadings.find(item => item.dataset.sourceAnchor === anchor);
            if (heading) {
                sourcePane.scrollTop += getSourceHeadingTop(heading) - headingThreshold;
                requestedSourceHeading = { heading, scrollY: sourcePane.scrollTop };
            } else if (!anchor) {
                requestedSourceHeading = null;
                sourcePane.scrollTop = 0;
            }
        } else if (readingHeading || !anchor) {
            position.SourceAnchor = anchor || null;
            position.SourceOffset = 0;
            position.SourceScrollY = 0;
        }
        publishPosition();
    }

    function getRestoredScroll(items, heading, scrollY, offset, getTop) {
        const headingTop = getTop(heading);
        const nextHeading = items[items.indexOf(heading) + 1];
        const maxOffset = nextHeading ? getTop(nextHeading) - headingTop - headingThreshold - 1 : Number.POSITIVE_INFINITY;
        return headingTop + scrollY + Math.min(offset, maxOffset);
    }

    function restorePosition(position) {
        if (showsSource) {
            sourcePane.scrollLeft = position.SourceScrollX;
        }
        if (position.JumpToAnchor) {
            jumpToHeading(position.Anchor);
            return;
        }

        if (showsReading) {
            const heading = headings.find(item => item.id === position.Anchor);
            if (heading) {
                window.scrollTo(0, getRestoredScroll(headings, heading, window.scrollY, position.Offset, getHeadingTop));
                requestedHeading = { heading, scrollY: window.scrollY };
            } else {
                window.scrollTo(0, position.ScrollY);
            }
        }

        if (showsSource) {
            const heading = sourceHeadings.find(item => item.dataset.sourceAnchor === position.SourceAnchor);
            if (heading) {
                sourcePane.scrollTop = getRestoredScroll(sourceHeadings, heading, sourcePane.scrollTop, position.SourceOffset, getSourceHeadingTop);
                requestedSourceHeading = { heading, scrollY: sourcePane.scrollTop };
            } else {
                sourcePane.scrollTop = position.SourceScrollY;
            }
        }
    }

    function loadMermaid() {
        if (!mermaidLoad) {
            mermaidLoad = new Promise(resolve => {
                const timeout = window.setTimeout(() => finishMermaidLoad(null), 10000);
                finishMermaidLoad = mermaid => {
                    window.clearTimeout(timeout);
                    finishMermaidLoad = null;
                    resolve(mermaid);
                };
                post({ type: "load-mermaid" });
            });
        }
        return mermaidLoad;
    }

    function provideMermaid(requestPageId, source) {
        if (requestPageId !== pageId || !finishMermaidLoad) {
            return;
        }

        let mermaid = null;
        try {
            if (source) {
                const script = document.createElement("script");
                script.nonce = scriptNonce;
                script.textContent = source;
                document.head.append(script);
                script.remove();
                window.mermaid.initialize({
                    startOnLoad: false,
                    securityLevel: "strict",
                    htmlLabels: false,
                    suppressErrorRendering: true
                });
                mermaid = window.mermaid;
            }
        } finally {
            finishMermaidLoad(mermaid);
        }
    }

    async function renderDiagrams(scope, exportId) {
        const blocks = scope.querySelectorAll("pre > code.language-mermaid");
        if (blocks.length === 0) {
            return 0;
        }

        const mermaid = await loadMermaid();
        let failed = 0;
        for (const [index, block] of Array.from(blocks).entries()) {
            const source = block.textContent;
            const placeholder = block.closest(".code-frame") || block.parentElement;
            try {
                if (!mermaid) {
                    throw new Error(ui.MermaidUnavailable);
                }

                const diagramId = exportId ? `docshelf-export-${exportId}-${index}` : `docshelf-diagram-${index}`;
                const { svg } = await mermaid.render(diagramId, source);
                const image = block.ownerDocument.createElement("img");
                image.className = "diagram";
                image.alt = ui.MermaidDiagram;
                const svgDocument = new DOMParser().parseFromString(svg, "image/svg+xml");
                const viewBox = svgDocument.documentElement.getAttribute("viewBox");
                const width = viewBox ? Number(viewBox.trim().split(/\s+/)[2]) : 0;
                if (Number.isFinite(width) && width > 0) {
                    image.width = Math.ceil(width);
                }

                if (exportId) {
                    image.src = "data:image/svg+xml;charset=utf-8," + encodeURIComponent(svg);
                    placeholder.replaceWith(image);
                    continue;
                }

                const imageUrl = URL.createObjectURL(new Blob([svg], { type: "image/svg+xml" }));
                image.src = imageUrl;
                try {
                    await image.decode();
                    placeholder.replaceWith(image);
                } finally {
                    URL.revokeObjectURL(imageUrl);
                }
            } catch (error) {
                failed++;
                const notice = document.createElement("p");
                notice.className = "diagram-error";
                notice.textContent = ui.MermaidError + " 쨌 " + (error?.message || ui.DiagramUnavailable);
                placeholder.before(notice);
            }
        }
        return failed;
    }

    function highlightCode(scope) {
        if (!window.hljs) {
            return;
        }

        for (const block of scope.querySelectorAll("pre > code:not(.language-mermaid)")) {
            const languageClass = Array.from(block.classList).find(name => name.startsWith("language-"));
            if (languageClass && window.hljs.getLanguage(languageClass.slice("language-".length))) {
                window.hljs.highlightElement(block);
            }
        }
    }

    function setAppearance(root, settings) {
        root.dataset.palette = settings.Palette;
        root.dataset.code = settings.CodePalette;
        root.dataset.font = settings.Font;
        root.dataset.lineNumbers = String(settings.LineNumbers);
        root.style.setProperty("--reader-size", `${settings.FontSize}px`);
        root.style.setProperty("--reader-leading", String(settings.LineHeight));
        root.style.setProperty("--reader-width", `${settings.ContentWidth}px`);
        root.style.setProperty("--link", settings.LinkColor);
        root.style.setProperty("--code-font", settings.CodeFontFamily);
    }

    function applyAppearance(settings) {
        const previousPosition = ready ? getReadingPosition() : null;
        setAppearance(document.documentElement, settings);
        if (previousPosition) {
            restorePosition(previousPosition);
            publishPosition();
        }
    }

    function decorateCodeBlocks(scope, allowCopy, includeLineNumbers = true) {
        for (const code of scope.querySelectorAll("pre > code")) {
            const block = code.parentElement;
            const source = code.textContent;
            const frame = document.createElement("div");
            frame.className = "code-frame";
            const toolbar = document.createElement("div");
            toolbar.className = "code-toolbar";
            const language = document.createElement("span");
            const languageClass = Array.from(code.classList).find(name => name.startsWith("language-"));
            language.textContent = languageClass ? languageClass.slice("language-".length) : ui.Code;
            toolbar.append(language);
            if (allowCopy) {
                const copy = document.createElement("button");
                copy.type = "button";
                copy.className = "code-copy";
                copy.textContent = ui.Copy;
                copy.setAttribute("aria-label", ui.CopyCode);
                copy.disabled = source.length === 0;
                copy.addEventListener("click", event => {
                    if (event.isTrusted) {
                        post({ type: "copy-code", text: source });
                    }
                });
                toolbar.append(copy);
            }
            block.before(frame);
            frame.append(toolbar, block);
            if (includeLineNumbers) {
                const count = source.replace(/\r?\n$/, "").split("\n").length;
                const numbers = document.createElement("span");
                numbers.className = "code-numbers";
                numbers.setAttribute("aria-hidden", "true");
                numbers.dataset.lines = Array.from({ length: count }, (_, index) => index + 1).join("\n");
                block.prepend(numbers);
            }
        }
    }

    function prepareExportLinks(body, options) {
        const linkPrefix = options.PagePrefix + "link/";
        const imagePrefix = options.PagePrefix + "image/";
        for (const link of body.querySelectorAll("a[href]")) {
            const href = link.getAttribute("href");
            if (href.startsWith("#")) {
                continue;
            }

            const suffix = href.startsWith(linkPrefix) ? href.slice(linkPrefix.length) : "";
            const target = /^\d+$/.test(suffix) ? options.ExternalLinks[Number(suffix)] : null;
            if (target) {
                link.setAttribute("href", target);
            } else {
                link.removeAttribute("href");
            }
        }

        for (const image of body.querySelectorAll("img")) {
            const source = image.getAttribute("src") || "";
            const index = source.startsWith(imagePrefix) ? source.slice(imagePrefix.length) : "";
            if (options.PrintLayout && /^\d+$/.test(index)) {
                setLocalImage(image, index);
                continue;
            }
            image.removeAttribute("src");
            if (/^\d+$/.test(index)) {
                image.setAttribute("data-docshelf-export-image", `${options.Id}:${index}`);
            }
        }
    }

    function preparePrintLinks(body, id) {
        const targets = new Map();
        for (const heading of body.querySelectorAll("[id]")) {
            const original = heading.id;
            heading.id = `print-${id}-${original}`;
            targets.set(original, heading.id);
        }

        for (const link of body.querySelectorAll('a[href^="#"]')) {
            const fragment = link.getAttribute("href").slice(1);
            let target = targets.get(fragment);
            if (!target) {
                try {
                    target = targets.get(decodeURIComponent(fragment));
                } catch (error) {
                    if (!(error instanceof URIError)) {
                        throw error;
                    }
                }
            }
            if (target) {
                link.setAttribute("href", "#" + encodeURIComponent(target));
            } else {
                link.removeAttribute("href");
            }
        }
    }

    async function preparePrintLayout(body, options) {
        const layout = options.PrintLayout;
        preparePrintLinks(body, options.Id);
        body.classList.add("pdf-print-root");
        setAppearance(body, layout.Appearance);
        body.style.setProperty("--pdf-content-height", `${layout.ContentHeight}mm`);
        printRoot = body;
        printStyle = document.createElement("style");
        printStyle.media = "print";
        printStyle.textContent = layout.PageStyle;
        document.head.append(printStyle);
        document.body.append(body);

        const loaded = await Promise.all(Array.from(body.querySelectorAll("img"), async image => {
            try {
                await image.decode();
                return true;
            } catch {
                const fallback = document.createElement("span");
                fallback.className = "pdf-missing-image";
                fallback.textContent = image.alt || ui.ImageUnavailable;
                image.replaceWith(fallback);
                return false;
            }
        }));
        return loaded.filter(result => !result).length;
    }

    async function prepareDocumentExport(options) {
        try {
            const template = document.createElement("template");
            template.innerHTML = `<main>${options.Body}</main>`;
            const body = template.content.firstElementChild;
            prepareExportLinks(body, options);
            if (options.KeepCodeHighlight) {
                highlightCode(body);
            }
            const failedDiagrams = await renderDiagrams(body, options.Id);
            if (documentExportId !== options.Id) {
                return;
            }
            decorateCodeBlocks(body, false, !options.PrintLayout);
            const missingImages = options.PrintLayout ? await preparePrintLayout(body, options) : 0;
            if (documentExportId === options.Id) {
                post({ type: "document-export", id: options.Id, body: options.PrintLayout ? null : body.outerHTML, failedDiagrams, missingImages });
            }
        } catch (error) {
            if (documentExportId === options.Id) {
                endDocumentExport(options.Id);
                post({ type: "document-export", id: options.Id, error: error?.message || ui.ExportPreparationError });
            }
        }
    }

    function beginDocumentExport(options) {
        if (!ready || options.PagePrefix !== pagePrefix) {
            return false;
        }

        endDocumentExport(documentExportId);
        documentExportId = options.Id;
        prepareDocumentExport(options);
        return true;
    }

    function endDocumentExport(id) {
        if (documentExportId === id) {
            documentExportId = null;
            printRoot?.remove();
            printStyle?.remove();
            printRoot = null;
            printStyle = null;
        }
    }

    document.addEventListener("click", event => {
        const link = event.target instanceof Element ? event.target.closest("a") : null;
        if (!link || !event.isTrusted) {
            return;
        }

        const href = link.getAttribute("href") || "";
        event.preventDefault();
        if (href.startsWith("#")) {
            jumpToHeading(decodeURIComponent(href.slice(1)));
            return;
        }

        const linkPrefix = pagePrefix + "link/";
        if (href.startsWith(linkPrefix) && /^[0-9]+$/.test(href.slice(linkPrefix.length))) {
            post({ type: "link", index: Number(href.slice(linkPrefix.length)) });
        }
    });

    function containsRenderedText(term) {
        return readingPane.innerText.toLowerCase().includes(term.toLowerCase());
    }

    function jumpToSourceMatch({ line, column, term }) {
        const text = sourcePane.textContent;
        let lineStart = 0;
        for (let number = 1; number < line; number++) {
            const nextBreak = text.indexOf("\n", lineStart);
            if (nextBreak < 0) {
                openFind(term);
                return;
            }
            lineStart = nextBreak + 1;
        }

        const lineEnd = text.indexOf("\n", lineStart);
        const lineText = text.slice(lineStart, lineEnd < 0 ? text.length : lineEnd);
        if (lineText.slice(column, column + term.length).toLowerCase() !== term.toLowerCase()) {
            openFind(term);
            return;
        }

        const range = document.createRange();
        const walker = document.createTreeWalker(sourcePane, NodeFilter.SHOW_TEXT);
        const first = lineStart + column;
        const last = first + term.length;
        let offset = 0;
        for (let node = walker.nextNode(); node; node = walker.nextNode()) {
            const end = offset + node.length;
            if (first >= offset && first < end) {
                range.setStart(node, first - offset);
            }
            if (last > offset && last <= end) {
                range.setEnd(node, last - offset);
                break;
            }
            offset = end;
        }

        sourcePane.focus({ preventScroll: true });
        const rect = range.getBoundingClientRect();
        const pane = sourcePane.getBoundingClientRect();
        sourcePane.scrollTop += rect.top - pane.top - sourcePane.clientHeight / 3;
        if (rect.left < pane.left || rect.right > pane.right) {
            sourcePane.scrollLeft += rect.left - pane.left - headingThreshold;
        }
        const selection = window.getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        publishPosition();
    }

    function openFind(term) {
        let bar = document.getElementById("docshelf-find");
        if (!bar) {
            bar = document.createElement("form");
            bar.id = "docshelf-find";

            const input = document.createElement("input");
            input.type = "search";
            input.placeholder = document.documentElement.lang === "ko" ? "문서에서 찾기" : "Find in document";
            input.setAttribute("aria-label", input.placeholder);
            const previous = document.createElement("button");
            previous.type = "button";
            previous.textContent = "↑";
            previous.setAttribute("aria-label", document.documentElement.lang === "ko" ? "이전" : "Previous");
            const next = document.createElement("button");
            next.type = "submit";
            next.textContent = "↓";
            next.setAttribute("aria-label", document.documentElement.lang === "ko" ? "다음" : "Next");
            const close = document.createElement("button");
            close.type = "button";
            close.textContent = "×";
            close.setAttribute("aria-label", document.documentElement.lang === "ko" ? "닫기" : "Close");
            const find = backwards => {
                if (input.value) {
                    input.blur();
                    window.find(input.value, false, backwards, true);
                    input.focus({ preventScroll: true });
                }
            };
            previous.addEventListener("click", () => find(true));
            bar.addEventListener("submit", event => {
                event.preventDefault();
                find(false);
            });
            bar.addEventListener("keydown", event => {
                if (event.key === "Escape") {
                    close.click();
                    event.stopPropagation();
                } else if (event.key === "Enter" && event.shiftKey) {
                    event.preventDefault();
                    find(true);
                }
            });
            close.addEventListener("click", () => {
                bar.remove();
                (showsSource ? sourcePane : readingPane).focus();
            });
            bar.append(input, previous, next, close);
            document.body.append(bar);
        }
        const input = bar.querySelector("input");
        if (term) {
            input.value = term;
            bar.requestSubmit();
        }
        input.focus();
        input.select();
    }

    document.addEventListener("keydown", event => {
        const primary = event.ctrlKey || event.metaKey;
        const key = event.key.toLowerCase();
        if (primary && !event.altKey && !event.shiftKey && key === "f") {
            event.preventDefault();
            if (!event.repeat) post({ type: "shortcut", key: "f" });
        } else if ((!event.ctrlKey && !event.metaKey && !event.altKey && !event.shiftKey && key === "f5")
            || (primary && !event.altKey && (key === "tab" || (!event.shiftKey && ["o", "k", "b", "w"].includes(key))
                || (event.shiftKey && key === "t")))) {
            event.preventDefault();
            if (!event.repeat) post({ type: "shortcut", key: event.shiftKey ? "shift+" + key : key });
        }
    });

    window.DocShelfView = { getReadingPosition, jumpToHeading, jumpToSourceMatch, containsRenderedText, openFind, applyAppearance, provideMermaid, beginDocumentExport, endDocumentExport };
    window.addEventListener("scroll", publishPosition, { passive: true });
    window.addEventListener("resize", publishPosition);
    sourcePane.addEventListener("scroll", publishPosition, { passive: true });

    function setLocalImage(image, index) {
        const source = /^\d+$/.test(index)
            ? (imageSources ??= JSON.parse(document.getElementById("docshelf-images").textContent))[Number(index)]
            : null;
        if (source) {
            image.src = source;
        } else {
            image.removeAttribute("src");
        }
    }

    function preparePage() {
        try {
            applyAppearance(appearance);
            highlightCode(readingPane);
            decorateCodeBlocks(readingPane, true);
        } finally {
            restorePosition(position);
            document.getElementById("docshelf-preview-loading")?.remove();
            ready = true;
            post({ type: "ready" });
            publishPosition();
        }

        if (showsReading) {
            window.requestAnimationFrame(() => window.requestAnimationFrame(() => {
                const prefix = pagePrefix + "image/";
                for (const image of readingPane.querySelectorAll("img")) {
                    const source = image.getAttribute("src") || "";
                    image.loading = "lazy";
                    setLocalImage(image, source.startsWith(prefix) ? source.slice(prefix.length) : "");
                }
                renderDiagrams(readingPane);
            }));
        }
    }

    preparePage();
})();
