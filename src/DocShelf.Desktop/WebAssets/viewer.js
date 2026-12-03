(() => {
    "use strict";

    const readingPane = document.querySelector("main");
    const sourcePane = document.getElementById("source-pane");
    const headings = Array.from(readingPane.querySelectorAll(":is(h1, h2, h3, h4, h5, h6)[id]"));
    const sourceHeadings = Array.from(sourcePane.querySelectorAll("[data-source-anchor]"));
    const showsReading = document.body.dataset.mode !== "source";
    const showsSource = document.body.dataset.mode !== "reading";
    const headingThreshold = 24;
    const position = JSON.parse(document.body.dataset.position);
    const appearance = JSON.parse(document.body.dataset.appearance);
    let sourceIsActive = showsSource && (!showsReading || position.SourceIsActive);
    let scrollFrame = 0;
    let ready = false;
    let documentExportId = null;
    let printRoot = null;
    let printStyle = null;
    let requestedHeading = null;
    let requestedSourceHeading = null;

    function post(message) {
        window.chrome.webview.postMessage(message);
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
            SourceIsActive: sourceIsActive
        };
    }

    function publishPosition() {
        if (ready && !scrollFrame) {
            scrollFrame = window.requestAnimationFrame(() => {
                scrollFrame = 0;
                post({ type: "position", position: getReadingPosition() });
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

    async function renderDiagrams(scope, exportId) {
        const blocks = scope.querySelectorAll("pre > code.language-mermaid");
        let failed = 0;
        if (window.mermaid) {
            window.mermaid.initialize({
                startOnLoad: false,
                securityLevel: "strict",
                htmlLabels: false,
                suppressErrorRendering: true
            });
        }

        for (const [index, block] of Array.from(blocks).entries()) {
            const source = block.textContent;
            try {
                if (!window.mermaid) {
                    throw new Error("Mermaid 라이브러리를 불러올 수 없습니다.");
                }

                const diagramId = exportId ? `docshelf-export-${exportId}-${index}` : `docshelf-diagram-${index}`;
                const { svg } = await window.mermaid.render(diagramId, source);
                const image = block.ownerDocument.createElement("img");
                image.className = "diagram";
                image.alt = "Mermaid 다이어그램";
                const svgDocument = new DOMParser().parseFromString(svg, "image/svg+xml");
                const viewBox = svgDocument.documentElement.getAttribute("viewBox");
                const width = viewBox ? Number(viewBox.trim().split(/\s+/)[2]) : 0;
                if (Number.isFinite(width) && width > 0) {
                    image.width = Math.ceil(width);
                }

                if (exportId) {
                    image.src = "data:image/svg+xml;charset=utf-8," + encodeURIComponent(svg);
                    block.parentElement.replaceWith(image);
                    continue;
                }

                const imageUrl = URL.createObjectURL(new Blob([svg], { type: "image/svg+xml" }));
                image.src = imageUrl;
                try {
                    await image.decode();
                    block.parentElement.replaceWith(image);
                } finally {
                    URL.revokeObjectURL(imageUrl);
                }
            } catch (error) {
                failed++;
                const notice = document.createElement("p");
                notice.className = "diagram-error";
                notice.textContent = "Mermaid 렌더링 오류 · " + (error?.message || "다이어그램을 표시할 수 없습니다.");
                block.parentElement.before(notice);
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
            language.textContent = languageClass ? languageClass.slice("language-".length) : "코드";
            toolbar.append(language);
            if (allowCopy) {
                const copy = document.createElement("button");
                copy.type = "button";
                copy.className = "code-copy";
                copy.setAttribute("aria-label", "코드 복사");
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
                continue;
            }
            image.removeAttribute("src");
            if (/^\d+$/.test(index)) {
                image.setAttribute("data-docshelf-export-image", `${options.Id}:${index}`);
            }
        }
    }

    function addExportContents(body) {
        const items = body.querySelectorAll(":is(h1, h2, h3, h4, h5, h6)[id]");
        if (items.length === 0) {
            return;
        }

        const contents = document.createElement("nav");
        contents.className = "export-toc";
        contents.setAttribute("aria-label", "문서 목차");
        const label = document.createElement("strong");
        label.textContent = "문서 목차";
        const list = document.createElement("ul");
        for (const heading of items) {
            const item = document.createElement("li");
            item.style.marginInlineStart = `${(Number(heading.tagName.slice(1)) - 1) * 0.8}em`;
            const link = document.createElement("a");
            link.setAttribute("href", "#" + encodeURIComponent(heading.id));
            link.textContent = heading.textContent.trim() || heading.id;
            item.append(link);
            list.append(item);
        }
        contents.append(label, list);
        body.prepend(contents);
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
                fallback.textContent = image.alt || "이미지를 표시할 수 없습니다.";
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
            highlightCode(body);
            const failedDiagrams = await renderDiagrams(body, options.Id);
            if (documentExportId !== options.Id) {
                return;
            }
            decorateCodeBlocks(body, false, !options.PrintLayout);
            if (options.IncludeContents) {
                addExportContents(body);
            }
            const missingImages = options.PrintLayout ? await preparePrintLayout(body, options) : 0;
            if (documentExportId === options.Id) {
                post({ type: "document-export", id: options.Id, body: options.PrintLayout ? null : body.outerHTML, failedDiagrams, missingImages });
            }
        } catch (error) {
            if (documentExportId === options.Id) {
                endDocumentExport(options.Id);
                post({ type: "document-export", id: options.Id, error: error?.message || "문서 내보내기 준비에 실패했습니다." });
            }
        }
    }

    function beginDocumentExport(options) {
        if (!ready || options.PagePrefix !== window.location.pathname) {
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

        const linkPrefix = window.location.pathname + "link/";
        if (href.startsWith(linkPrefix) && /^[0-9]+$/.test(href.slice(linkPrefix.length))) {
            post({ type: "link", index: Number(href.slice(linkPrefix.length)) });
        }
    });

    function containsRenderedText(term) {
        return readingPane.innerText.toLowerCase().includes(term.toLowerCase());
    }

    window.DocShelfView = { getReadingPosition, jumpToHeading, containsRenderedText, applyAppearance, beginDocumentExport, endDocumentExport };
    window.addEventListener("scroll", () => {
        if (showsReading && ready) {
            sourceIsActive = false;
        }
        publishPosition();
    }, { passive: true });
    window.addEventListener("resize", publishPosition);
    sourcePane.addEventListener("scroll", () => {
        if (showsSource && ready) {
            sourceIsActive = true;
        }
        publishPosition();
    }, { passive: true });

    async function preparePage() {
        try {
            applyAppearance(appearance);
            const images = Array.from(document.images, image => image.decode().catch(() => {}));
            highlightCode(readingPane);
            await Promise.all([renderDiagrams(readingPane), ...images]);
            decorateCodeBlocks(readingPane, true);
        } finally {
            restorePosition(position);
            ready = true;
            post({ type: "ready" });
            publishPosition();
        }
    }

    preparePage();
})();
