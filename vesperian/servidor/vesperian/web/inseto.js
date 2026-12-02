// O mascote do Vesperian: um insetinho de máscara branca. Mesmo desenho do agente do Windows (InsetoDoAgente.cs).
const PALETA = ["#E8604C", "#F08A24", "#E0B000", "#78B82A", "#2FA66A", "#1FA3B0", "#3B82E0", "#5E5BD8", "#A25AD6", "#E0509C"];

function corDoAgente(indice) {
  return PALETA[((indice % 10) + 10) % 10];
}

function inseto(indice = 7, estado = "parado", tamanho = 64) {
  const cor = corDoAgente(indice);
  const sinal = { pensando: "?", esperando_voce: "!", esperando_permissao: "!", feita: "✓", falhou: "×" }[estado] || "";
  const classe = ["rodando", "trabalhando"].includes(estado) ? "inseto voando" : "inseto";
  return `
<svg class="${classe}" width="${tamanho}" height="${tamanho}" viewBox="0 0 100 100" aria-hidden="true">
  <defs><linearGradient id="casco${indice}" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="#34304C"/><stop offset="1" stop-color="#1C1A2B"/></linearGradient></defs>
  <g class="asas" fill="${cor}" fill-opacity=".6" stroke="${cor}" stroke-width="1.5">
    <ellipse class="asa-e" cx="25" cy="48" rx="14" ry="9" transform="rotate(-25 38 52)"/>
    <ellipse class="asa-d" cx="75" cy="48" rx="14" ry="9" transform="rotate(25 62 52)"/>
  </g>
  <g stroke="#1C1A2B" stroke-width="3" stroke-linecap="round"><line x1="42" y1="84" x2="38" y2="94"/><line x1="58" y1="84" x2="62" y2="94"/></g>
  <path d="M50 40 C70 40 74 70 66 84 L34 84 C26 70 30 40 50 40Z" fill="url(#casco${indice})"/>
  <path d="M38 70 Q50 78 62 70" fill="none" stroke="${cor}" stroke-width="2" stroke-opacity=".8"/>
  <g fill="none" stroke="#F4F1EA" stroke-width="3.2" stroke-linecap="round">
    <path d="M40 22 C36 12 30 8 26 4"/><path d="M60 22 C64 12 70 8 74 4"/></g>
  <circle cx="25.5" cy="3.5" r="3.5" fill="${cor}"/><circle cx="74.5" cy="3.5" r="3.5" fill="${cor}"/>
  <path d="M50 15.5 C68 15.5 72 31.5 68 43.5 C64 53.5 56 57.5 50 59.5 C44 57.5 36 53.5 32 43.5 C28 31.5 32 15.5 50 15.5Z" fill="#C9C3B8"/>
  <path d="M50 14 C68 14 72 30 68 42 C64 52 56 56 50 58 C44 56 36 52 32 42 C28 30 32 14 50 14Z" fill="#F4F1EA"/>
  <g class="olhos" fill="#0B0A12"><ellipse cx="42.5" cy="35" rx="4.5" ry="7"/><ellipse cx="57.5" cy="35" rx="4.5" ry="7"/></g>
  <circle cx="41.5" cy="32" r="1.5" fill="#fff"/><circle cx="56.5" cy="32" r="1.5" fill="#fff"/>
  ${sinal ? `<text x="80" y="30" font-size="18" font-weight="700" fill="${estado === "falhou" ? "#E5484D" : cor}">${sinal}</text>` : ""}
</svg>`;
}
