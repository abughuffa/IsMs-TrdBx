// Helpers for the ImpulseTimeline component (Pages/TrdBx/Reports/Components/ImpulseTimeline.razor).
// Loaded by the component as a JavaScript module, so no page needs a <script> tag for it.

/** Scrolls the chart container so that the x position (in px, inside the SVG) is centered. */
export function centerOnX(container, x) {
    if (!container) return;
    const left = Math.max(0, x - container.clientWidth / 2);
    container.scrollTo({ left, behavior: 'smooth' });
}
