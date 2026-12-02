(() => {
    "use strict";

    const headings = Array.from(document.querySelectorAll("main :is(h1, h2, h3, h4, h5, h6)[id]"));
    const headingThreshold = 24;
    const position = JSON.parse(document.body.dataset.position);
    let scrollFrame = 0;
    let ready = false;
    let requestedHeading = null;

    function post(message) {
        window.chrome.webview.postMessage(message);
    }

    function getReadingPosition() {
        const scrollY = window.scrollY;
        let currentHeading = requestedHeading?.scrollY === scrollY ? requestedHeading.heading : null;
        if (!currentHeading) {
            requestedHeading = null;
            for (const heading of headings) {
                if (heading.getBoundingClientRect().top > headingThreshold) {
                    break;
                }
                currentHeading = heading;
            }
        }

        return {
            Anchor: currentHeading?.id ?? null,
            Offset: currentHeading ? -currentHeading.getBoundingClientRect().top : 0,
            ScrollY: scrollY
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
        const heading = document.getElementById(anchor);
        if (heading) {
            heading.scrollIntoView({ block: "start" });
            requestedHeading = { heading, scrollY: window.scrollY };
        } else if (!anchor) {
            requestedHeading = null;
            window.scrollTo(0, 0);
        }
        publishPosition();
    }

    function restorePosition() {
        if (position.JumpToAnchor) {
            jumpToHeading(position.Anchor);
            return;
        }

        const heading = headings.find(item => item.id === position.Anchor);
        if (!heading) {
            window.scrollTo(0, position.ScrollY);
            return;
        }

        const headingTop = heading.getBoundingClientRect().top + window.scrollY;
        const nextHeading = headings[headings.indexOf(heading) + 1];
        const maxOffset = nextHeading
            ? nextHeading.getBoundingClientRect().top + window.scrollY - headingTop - headingThreshold - 1
            : Number.POSITIVE_INFINITY;
        window.scrollTo(0, headingTop + Math.min(position.Offset, maxOffset));
        requestedHeading = { heading, scrollY: window.scrollY };
    }

    async function renderDiagrams() {
        const blocks = document.querySelectorAll("pre > code.language-mermaid");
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

                const { svg } = await window.mermaid.render("docshelf-diagram-" + index, source);
                const image = new Image();
                image.className = "diagram";
                image.alt = "Mermaid 다이어그램";
                const svgDocument = new DOMParser().parseFromString(svg, "image/svg+xml");
                const viewBox = svgDocument.documentElement.getAttribute("viewBox");
                const width = viewBox ? Number(viewBox.trim().split(/\s+/)[2]) : 0;
                if (Number.isFinite(width) && width > 0) {
                    image.width = Math.ceil(width);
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
                const notice = document.createElement("p");
                notice.className = "diagram-error";
                notice.textContent = "Mermaid 렌더링 오류 · " + (error?.message || "다이어그램을 표시할 수 없습니다.");
                block.parentElement.before(notice);
            }
        }
    }

    function highlightCode() {
        if (!window.hljs) {
            return;
        }

        for (const block of document.querySelectorAll("pre > code:not(.language-mermaid)")) {
            const languageClass = Array.from(block.classList).find(name => name.startsWith("language-"));
            if (languageClass && window.hljs.getLanguage(languageClass.slice("language-".length))) {
                window.hljs.highlightElement(block);
            }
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

    window.DocShelfView = { getReadingPosition, jumpToHeading };
    window.addEventListener("scroll", publishPosition, { passive: true });
    window.addEventListener("resize", publishPosition);

    async function preparePage() {
        try {
            const images = Array.from(document.images, image => image.decode().catch(() => {}));
            highlightCode();
            await Promise.all([renderDiagrams(), ...images]);
        } finally {
            restorePosition();
            ready = true;
            post({ type: "ready" });
            publishPosition();
        }
    }

    preparePage();
})();
