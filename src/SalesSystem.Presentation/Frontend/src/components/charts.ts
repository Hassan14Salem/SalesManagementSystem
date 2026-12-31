import { esc } from "./ui";

export interface LineSeries {
  name: string;
  color: string;
  areaFill?: boolean;
}

export interface TrendDataPoint {
  label: string;
  values: number[]; // values corresponding to series
}

export function renderLineTrendChart(
  series: LineSeries[],
  points: TrendDataPoint[],
  height = 240
): string {
  if (points.length === 0) {
    return `<div class="h-[${height}px] flex items-center justify-center text-xs text-ink-muted">No data available</div>`;
  }

  const padding = { top: 20, right: 30, bottom: 40, left: 60 };
  const width = 700;
  const chartW = width - padding.left - padding.right;
  const chartH = height - padding.top - padding.bottom;

  // Find max across all series
  let maxVal = 0;
  for (const pt of points) {
    for (const v of pt.values) {
      if (v > maxVal) maxVal = v;
    }
  }
  if (maxVal <= 0) maxVal = 100;

  // Round maxVal to a neat ceiling
  const magnitude = Math.pow(10, Math.floor(Math.log10(maxVal)));
  const normalized = maxVal / magnitude;
  const niceMultiplier = normalized <= 2 ? 2 : normalized <= 5 ? 5 : 10;
  const niceMax = niceMultiplier * magnitude;

  const getX = (index: number) => {
    if (points.length === 1) return padding.left + chartW / 2;
    return padding.left + (index / (points.length - 1)) * chartW;
  };

  const getY = (val: number) => {
    const clamped = Math.max(0, val);
    return padding.top + chartH - (clamped / niceMax) * chartH;
  };

  // Gridlines (4 intervals)
  let gridSvg = "";
  for (let i = 0; i <= 4; i++) {
    const yVal = (niceMax / 4) * i;
    const yPos = getY(yVal);
    gridSvg += `
      <line x1="${padding.left}" y1="${yPos}" x2="${width - padding.right}" y2="${yPos}" stroke="#E2E8F0" stroke-dasharray="3,3" />
      <text x="${padding.left - 8}" y="${yPos + 4}" font-size="10" fill="#94A3B8" text-anchor="end">${formatNumberShort(yVal)}</text>
    `;
  }

  // X-axis labels
  let xLabelsSvg = "";
  points.forEach((pt, idx) => {
    const xPos = getX(idx);
    xLabelsSvg += `
      <text x="${xPos}" y="${height - 12}" font-size="10" fill="#64748B" text-anchor="middle">${esc(pt.label)}</text>
    `;
  });

  // Series Paths
  let pathsSvg = "";
  series.forEach((s, sIdx) => {
    if (points.length === 0) return;

    const coords = points.map((pt, pIdx) => ({
      x: getX(pIdx),
      y: getY(pt.values[sIdx] ?? 0),
      val: pt.values[sIdx] ?? 0
    }));

    const pathData = coords.map((c, i) => `${i === 0 ? "M" : "L"} ${c.x.toFixed(1)} ${c.y.toFixed(1)}`).join(" ");

    // Optional gradient fill
    let areaSvg = "";
    if (s.areaFill) {
      const areaData = `${pathData} L ${coords[coords.length - 1].x.toFixed(1)} ${padding.top + chartH} L ${coords[0].x.toFixed(1)} ${padding.top + chartH} Z`;
      const gradId = `grad_${sIdx}_${Math.random().toString(36).substring(2, 7)}`;
      areaSvg = `
        <defs>
          <linearGradient id="${gradId}" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stop-color="${s.color}" stop-opacity="0.25" />
            <stop offset="100%" stop-color="${s.color}" stop-opacity="0.02" />
          </linearGradient>
        </defs>
        <path d="${areaData}" fill="url(#${gradId})" />
      `;
    }

    // Circles for points
    const circles = coords
      .map(
        (c) => `
        <circle cx="${c.x.toFixed(1)}" cy="${c.y.toFixed(1)}" r="4" fill="${s.color}" stroke="#FFFFFF" stroke-width="2">
          <title>${esc(s.name)}: ${c.val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</title>
        </circle>`
      )
      .join("");

    pathsSvg += `
      ${areaSvg}
      <path d="${pathData}" fill="none" stroke="${s.color}" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" />
      ${circles}
    `;
  });

  // Legend HTML
  const legendHtml = `
    <div class="flex items-center gap-4 mb-2 text-xs">
      ${series
        .map(
          (s) => `
        <div class="flex items-center gap-1.5 font-medium text-ink-secondary">
          <span class="w-3 h-3 rounded-full shrink-0" style="background-color: ${s.color};"></span>
          <span>${esc(s.name)}</span>
        </div>`
        )
        .join("")}
    </div>
  `;

  return `
    <div class="w-full">
      ${legendHtml}
      <div class="w-full overflow-x-auto">
        <svg viewBox="0 0 ${width} ${height}" class="w-full h-[${height}px] min-w-[500px] overflow-visible" preserveAspectRatio="none">
          ${gridSvg}
          ${xLabelsSvg}
          ${pathsSvg}
        </svg>
      </div>
    </div>
  `;
}

export interface BarGroupPoint {
  label: string;
  bars: { name: string; value: number; color: string }[];
}

export function renderGroupedBarChart(
  points: BarGroupPoint[],
  height = 240
): string {
  if (points.length === 0) {
    return `<div class="h-[${height}px] flex items-center justify-center text-xs text-ink-muted">No data available</div>`;
  }

  const padding = { top: 20, right: 30, bottom: 40, left: 60 };
  const width = 700;
  const chartW = width - padding.left - padding.right;
  const chartH = height - padding.top - padding.bottom;

  let maxVal = 0;
  for (const pt of points) {
    for (const b of pt.bars) {
      if (b.value > maxVal) maxVal = b.value;
    }
  }
  if (maxVal <= 0) maxVal = 100;

  const magnitude = Math.pow(10, Math.floor(Math.log10(maxVal)));
  const normalized = maxVal / magnitude;
  const niceMultiplier = normalized <= 2 ? 2 : normalized <= 5 ? 5 : 10;
  const niceMax = niceMultiplier * magnitude;

  // Gridlines
  let gridSvg = "";
  for (let i = 0; i <= 4; i++) {
    const yVal = (niceMax / 4) * i;
    const yPos = padding.top + chartH - (yVal / niceMax) * chartH;
    gridSvg += `
      <line x1="${padding.left}" y1="${yPos}" x2="${width - padding.right}" y2="${yPos}" stroke="#E2E8F0" stroke-dasharray="3,3" />
      <text x="${padding.left - 8}" y="${yPos + 4}" font-size="10" fill="#94A3B8" text-anchor="end">${formatNumberShort(yVal)}</text>
    `;
  }

  const groupWidth = chartW / points.length;
  let barsSvg = "";
  let xLabelsSvg = "";

  points.forEach((pt, gIdx) => {
    const groupX = padding.left + gIdx * groupWidth;
    const barWidth = Math.min(22, (groupWidth * 0.7) / pt.bars.length);
    const totalBarsWidth = barWidth * pt.bars.length + (pt.bars.length - 1) * 3;
    const startX = groupX + (groupWidth - totalBarsWidth) / 2;

    pt.bars.forEach((b, bIdx) => {
      const bX = startX + bIdx * (barWidth + 3);
      const bH = Math.max(0, (b.value / niceMax) * chartH);
      const bY = padding.top + chartH - bH;

      barsSvg += `
        <rect x="${bX.toFixed(1)}" y="${bY.toFixed(1)}" width="${barWidth.toFixed(1)}" height="${bH.toFixed(1)}" rx="3" fill="${b.color}">
          <title>${esc(b.name)}: ${b.value.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</title>
        </rect>
      `;
    });

    xLabelsSvg += `
      <text x="${groupX + groupWidth / 2}" y="${height - 12}" font-size="10" fill="#64748B" text-anchor="middle">${esc(pt.label)}</text>
    `;
  });

  // Extract unique series names for legend
  const uniqueSeries: { name: string; color: string }[] = [];
  points[0]?.bars.forEach((b) => {
    if (!uniqueSeries.some((s) => s.name === b.name)) {
      uniqueSeries.push({ name: b.name, color: b.color });
    }
  });

  const legendHtml = `
    <div class="flex items-center gap-4 mb-2 text-xs">
      ${uniqueSeries
        .map(
          (s) => `
        <div class="flex items-center gap-1.5 font-medium text-ink-secondary">
          <span class="w-3 h-3 rounded-sm shrink-0" style="background-color: ${s.color};"></span>
          <span>${esc(s.name)}</span>
        </div>`
        )
        .join("")}
    </div>
  `;

  return `
    <div class="w-full">
      ${legendHtml}
      <div class="w-full overflow-x-auto">
        <svg viewBox="0 0 ${width} ${height}" class="w-full h-[${height}px] min-w-[500px]" preserveAspectRatio="none">
          ${gridSvg}
          ${xLabelsSvg}
          ${barsSvg}
        </svg>
      </div>
    </div>
  `;
}

export interface DonutSlice {
  label: string;
  value: number;
  color: string;
  percentage: number;
}

export function renderDonutChart(
  slices: DonutSlice[],
  centerLabel: string,
  centerValue: string,
  size = 200
): string {
  if (slices.length === 0 || slices.every((s) => s.value <= 0)) {
    return `<div class="h-[${size}px] flex items-center justify-center text-xs text-ink-muted">No distribution data</div>`;
  }

  const cx = size / 2;
  const cy = size / 2;
  const radius = (size / 2) - 16;
  const innerRadius = radius * 0.65;

  let currentAngle = -Math.PI / 2;
  let pathsSvg = "";

  slices.forEach((slice) => {
    if (slice.percentage <= 0) return;
    const sliceAngle = (slice.percentage / 100) * (2 * Math.PI);
    const endAngle = currentAngle + sliceAngle;

    const x1 = cx + radius * Math.cos(currentAngle);
    const y1 = cy + radius * Math.sin(currentAngle);
    const x2 = cx + radius * Math.cos(endAngle);
    const y2 = cy + radius * Math.sin(endAngle);

    const x3 = cx + innerRadius * Math.cos(endAngle);
    const y3 = cy + innerRadius * Math.sin(endAngle);
    const x4 = cx + innerRadius * Math.cos(currentAngle);
    const y4 = cy + innerRadius * Math.sin(currentAngle);

    const largeArc = sliceAngle > Math.PI ? 1 : 0;

    const d = `
      M ${x1.toFixed(2)} ${y1.toFixed(2)}
      A ${radius} ${radius} 0 ${largeArc} 1 ${x2.toFixed(2)} ${y2.toFixed(2)}
      L ${x3.toFixed(2)} ${y3.toFixed(2)}
      A ${innerRadius} ${innerRadius} 0 ${largeArc} 0 ${x4.toFixed(2)} ${y4.toFixed(2)}
      Z
    `;

    pathsSvg += `
      <path d="${d}" fill="${slice.color}" stroke="#FFFFFF" stroke-width="2">
        <title>${esc(slice.label)}: ${slice.value.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} (${slice.percentage.toFixed(1)}%)</title>
      </path>
    `;

    currentAngle = endAngle;
  });

  const legendHtml = `
    <div class="space-y-1.5 text-xs flex-1 max-w-sm">
      ${slices
        .slice(0, 6)
        .map(
          (s) => `
        <div class="flex items-center justify-between gap-2">
          <div class="flex items-center gap-2 min-w-0">
            <span class="w-2.5 h-2.5 rounded-full shrink-0" style="background-color: ${s.color};"></span>
            <span class="truncate text-ink-secondary">${esc(s.label)}</span>
          </div>
          <div class="font-medium text-ink shrink-0">${s.percentage.toFixed(1)}% <span class="text-[10px] text-ink-muted">(${formatNumberShort(s.value)})</span></div>
        </div>`
        )
        .join("")}
    </div>
  `;

  return `
    <div class="flex flex-col sm:flex-row items-center gap-6">
      <div class="relative shrink-0" style="width: ${size}px; height: ${size}px;">
        <svg width="${size}" height="${size}" viewBox="0 0 ${size} ${size}">
          ${pathsSvg}
        </svg>
        <div class="absolute inset-0 flex flex-col items-center justify-center pointer-events-none text-center p-2">
          <span class="text-[11px] font-medium text-ink-muted leading-tight">${esc(centerLabel)}</span>
          <span class="text-xs font-bold text-ink mt-0.5">${esc(centerValue)}</span>
        </div>
      </div>
      ${legendHtml}
    </div>
  `;
}

export function renderProgressBar(
  percentage: number,
  label: string,
  valueText: string,
  colorClass = "bg-primary"
): string {
  const clamped = Math.min(100, Math.max(0, percentage));
  return `
    <div class="space-y-1">
      <div class="flex items-center justify-between text-xs">
        <span class="text-ink-secondary truncate">${esc(label)}</span>
        <span class="font-semibold text-ink">${esc(valueText)}</span>
      </div>
      <div class="w-full bg-surface-muted rounded-full h-2 overflow-hidden border border-border">
        <div class="${colorClass} h-full rounded-full transition-all duration-300" style="width: ${clamped.toFixed(1)}%;"></div>
      </div>
    </div>
  `;
}

function formatNumberShort(num: number): string {
  if (Math.abs(num) >= 1_000_000) return `${(num / 1_000_000).toFixed(1)}M`;
  if (Math.abs(num) >= 1_000) return `${(num / 1_000).toFixed(1)}k`;
  return num.toLocaleString(undefined, { maximumFractionDigits: 0 });
}
