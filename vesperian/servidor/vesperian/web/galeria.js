// Galeria de aparências dos agentes: bichinhos chibi montados por peças (corpo, orelhas, cabelo, chapéu, olhos e
// detalhes) numa caixa 48 x 48. Cada estado tem uma reação (respira, digita, pensa, pula, treme, cochila) e os olhos
// seguem o mouse. Todos os desenhos são originais.

class Html {
  constructor(texto) {
    this.texto = texto;
  }
}

const ESPECIAIS = new Set(["viewBox"]);

function juntar(filhos) {
  return filhos
    .flat(Infinity)
    .filter((f) => f != null && f !== false && f !== true && f !== "")
    .map((f) => (f instanceof Html ? f.texto : escapar(String(f))))
    .join("");
}

function h(tag, props, ...filhos) {
  if (typeof tag === "function") return tag({ ...props, children: filhos });
  let atributos = "";
  for (const [nome, valor] of Object.entries(props || {})) {
    if (valor == null || valor === false) continue;
    const attr = nome === "className" ? "class" : ESPECIAIS.has(nome) ? nome : nome.replace(/[A-Z]/g, (m) => "-" + m.toLowerCase());
    atributos += ` ${attr}="${escapar(String(valor))}"`;
  }
  return new Html(`<${tag}${atributos}>${juntar(filhos)}</${tag}>`);
}

function Frag({ children }) {
  return new Html(juntar(children));
}

function escapar(texto) {
  return texto.replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);
}

let desenhos = 0;

const PELE = ["#F6D2B8", "#E8B48F", "#C68A62", "#8D5B3E"];

const GALERIA = [
  // Insetos──────────────────────────────────────────────────────────
  { id: "inseto", nome: "Inseto de máscara", grupo: "Insetos", c: ["#1C1A2B", "#8466FF"], corpo: "oval", olhos: "mascara", orelhas: "antenas" },
  { id: "abelha-zumzum", nome: "Zumzum, a abelha", grupo: "Insetos", c: ["#FACC15", "#1F1B24"], corpo: "oval", orelhas: "antenas", detalhes: ["listras", "asas"] },
  { id: "joaninha-pintada", nome: "Pintada, a joaninha", grupo: "Insetos", c: ["#DC2626", "#1F1B24"], corpo: "redondo", orelhas: "antenas", detalhes: ["manchas"] },
  { id: "borboleta-aurora", nome: "Aurora, a borboleta", grupo: "Insetos", c: ["#C084FC", "#F472B6"], corpo: "oval", orelhas: "antenas", olhos: "anime", olho: "#7C3AED", detalhes: ["asas-fada", "bochechas"] },
  { id: "besouro-tanque", nome: "Tanque, o besouro", grupo: "Insetos", c: ["#065F46", "#34D399"], corpo: "oval", orelhas: "chifres", detalhes: ["casca"] },
  { id: "vagalume-lume", nome: "Lume, o vaga-lume", grupo: "Insetos", c: ["#1E3A8A", "#FDE047"], corpo: "oval", orelhas: "antenas", detalhes: ["brilho", "asas"] },
  { id: "louva-deus-zen", nome: "Zen, o louva-a-deus", grupo: "Insetos", c: ["#4ADE80", "#166534"], corpo: "oval", orelhas: "antenas", olhos: "anime", olho: "#14532D" },
  { id: "formiga-operaria", nome: "Operária, a formiga", grupo: "Insetos", c: ["#7C2D12", "#FBBF24"], corpo: "redondo", orelhas: "antenas", chapeu: "bone" },
  { id: "inseto-mascara-ciano", nome: "Inseto de máscara ciano", grupo: "Insetos", c: ["#1C1A2B", "#22D3EE"], corpo: "oval", olhos: "mascara", orelhas: "chifres" },
  { id: "inseto-mascara-brasa", nome: "Inseto de máscara brasa", grupo: "Insetos", c: ["#2A1414", "#FB923C"], corpo: "oval", olhos: "mascara", orelhas: "antenas", detalhes: ["gola"] },

  // Robôs────────────────────────────────────────────────────────────
  { id: "robo-caixa", nome: "Caixote, o robô", grupo: "Robôs", c: ["#94A3B8", "#2563EB"], corpo: "caixa", orelhas: "antena-robo", olhos: "led" },
  { id: "robo-antena", nome: "Antenildo", grupo: "Robôs", c: ["#FB923C", "#1F2937"], corpo: "caixa", orelhas: "antena-robo", olhos: "bolinha", detalhes: ["bochechas"] },
  { id: "droide-bola", nome: "Bolota, o droide", grupo: "Robôs", c: ["#F8FAFC", "#F97316"], corpo: "redondo", olhos: "ciclope", olho: "#0EA5E9", detalhes: ["faixa"] },
  { id: "mecha-mini", nome: "Minimecha", grupo: "Robôs", c: ["#E5E7EB", "#DC2626"], corpo: "caixa", orelhas: "chifres", olhos: "visor" },
  { id: "robo-retro", nome: "Retrô 1950", grupo: "Robôs", c: ["#A3A3A3", "#B91C1C"], corpo: "caixa", orelhas: "antena-robo", olhos: "oculos" },
  { id: "androide-visor", nome: "Androide de visor", grupo: "Robôs", c: ["#CBD5E1", "#06B6D4"], corpo: "oval", olhos: "visor" },
  { id: "robo-ciclope", nome: "Olhão, o robô", grupo: "Robôs", c: ["#FDE047", "#3F3F46"], corpo: "caixa", olhos: "ciclope", olho: "#DC2626", orelhas: "antena-robo" },
  { id: "robo-faxineiro", nome: "Vassourinha", grupo: "Robôs", c: ["#4ADE80", "#0F766E"], corpo: "redondo", olhos: "led", chapeu: "bone" },
  { id: "robo-contador", nome: "Calculino", grupo: "Robôs", c: ["#60A5FA", "#1E3A8A"], corpo: "caixa", olhos: "oculos", detalhes: ["gravata", "calculadora"] },

  // Bichinhos────────────────────────────────────────────────────────
  { id: "gato-mingau", nome: "Mingau, o gato", grupo: "Bichinhos", c: ["#F8FAFC", "#FDA4AF"], corpo: "redondo", orelhas: "gato", detalhes: ["bigodes", "bochechas"] },
  { id: "gato-noite", nome: "Noite, a gata preta", grupo: "Bichinhos", c: ["#27272A", "#FDE047"], corpo: "redondo", orelhas: "gato", olhos: "anime", olho: "#FACC15", detalhes: ["bigodes"] },
  { id: "gato-laranja", nome: "Tigrão, o gato laranja", grupo: "Bichinhos", c: ["#FB923C", "#FED7AA"], corpo: "redondo", orelhas: "gato", detalhes: ["listras", "bigodes"] },
  { id: "cachorro-caramelo", nome: "Caramelo", grupo: "Bichinhos", c: ["#D97706", "#FDE68A"], corpo: "redondo", orelhas: "cachorro", detalhes: ["focinho"] },
  { id: "cachorro-pintado", nome: "Pintado, o dálmata", grupo: "Bichinhos", c: ["#F8FAFC", "#1F2937"], corpo: "redondo", orelhas: "cachorro", detalhes: ["manchas", "focinho"] },
  { id: "raposa-brasa", nome: "Brasa, a raposa", grupo: "Bichinhos", c: ["#EA580C", "#FFF7ED"], corpo: "redondo", orelhas: "raposa", detalhes: ["barriga", "focinho"] },
  { id: "urso-mel", nome: "Mel, o urso", grupo: "Bichinhos", c: ["#92400E", "#FCD34D"], corpo: "redondo", orelhas: "urso", detalhes: ["focinho", "barriga"] },
  { id: "panda-bambu", nome: "Bambu, o panda", grupo: "Bichinhos", c: ["#F8FAFC", "#18181B"], corpo: "redondo", orelhas: "urso", olhos: "mascara", detalhes: ["bochechas"] },
  { id: "coelho-nuvem", nome: "Nuvem, o coelho", grupo: "Bichinhos", c: ["#F1F5F9", "#F9A8D4"], corpo: "redondo", orelhas: "coelho", detalhes: ["bochechas", "nariz"] },
  { id: "coruja-sabida", nome: "Sabida, a coruja", grupo: "Bichinhos", c: ["#78350F", "#FDE68A"], corpo: "oval", orelhas: "penacho", olhos: "oculos", detalhes: ["bico", "barriga"] },
  { id: "pinguim-gelinho", nome: "Gelinho, o pinguim", grupo: "Bichinhos", c: ["#1E293B", "#F8FAFC"], corpo: "oval", detalhes: ["bico", "barriga", "cachecol"] },
  { id: "sapo-lagoa", nome: "Lagoa, o sapo", grupo: "Bichinhos", c: ["#22C55E", "#BBF7D0"], corpo: "oval", olhos: "bolinha", detalhes: ["barriga", "bochechas"] },
  { id: "capivara-zen", nome: "Capi, a capivara", grupo: "Bichinhos", c: ["#A16207", "#713F12"], corpo: "caixa", orelhas: "urso", olhos: "sono", detalhes: ["focinho"] },
  { id: "preguica-calma", nome: "Calma, a preguiça", grupo: "Bichinhos", c: ["#A8A29E", "#57534E"], corpo: "redondo", olhos: "mascara", detalhes: ["focinho"] },
  { id: "polvo-tinta", nome: "Tinta, o polvo", grupo: "Bichinhos", c: ["#F472B6", "#FBCFE8"], corpo: "redondo", detalhes: ["tentaculos", "bochechas"] },
  { id: "peixe-bolha", nome: "Bolha, o peixe", grupo: "Bichinhos", c: ["#38BDF8", "#FDE047"], corpo: "oval", orelhas: "barbatanas", detalhes: ["listras"] },
  { id: "hamster-bochecha", nome: "Bochecha, o hamster", grupo: "Bichinhos", c: ["#FDBA74", "#FFF7ED"], corpo: "redondo", orelhas: "urso", detalhes: ["barriga", "bochechas", "nariz"] },
  { id: "morcego-noturno", nome: "Noturno, o morcego", grupo: "Bichinhos", c: ["#4C1D95", "#C4B5FD"], corpo: "redondo", orelhas: "morcego", detalhes: ["asas-morcego", "presas"] },
  { id: "galinha-pintadinha", nome: "Cocó, a galinha", grupo: "Bichinhos", c: ["#F8FAFC", "#EF4444"], corpo: "oval", orelhas: "penacho", detalhes: ["bico"] },
  { id: "lobo-prata", nome: "Prata, o lobo", grupo: "Bichinhos", c: ["#9CA3AF", "#F3F4F6"], corpo: "redondo", orelhas: "raposa", olhos: "anime", olho: "#2563EB", detalhes: ["focinho", "barriga"] },

  // Gosminhas────────────────────────────────────────────────────────
  { id: "gosma-verde", nome: "Gosminha verde", grupo: "Gosminhas", c: ["#4ADE80", "#BBF7D0"], corpo: "gota", detalhes: ["brilho"] },
  { id: "gosma-azul", nome: "Gosminha azul", grupo: "Gosminhas", c: ["#60A5FA", "#DBEAFE"], corpo: "gota", detalhes: ["brilho", "bochechas"] },
  { id: "gosma-rosa", nome: "Gosminha rosa", grupo: "Gosminhas", c: ["#F472B6", "#FCE7F3"], corpo: "gota", olhos: "anime", olho: "#9D174D", detalhes: ["brilho", "bochechas"] },
  { id: "gosma-lava", nome: "Gosma de lava", grupo: "Gosminhas", c: ["#F97316", "#FDE047"], corpo: "gota", detalhes: ["chamas"] },
  { id: "gosma-gelo", nome: "Gosma de gelo", grupo: "Gosminhas", c: ["#A5F3FC", "#ECFEFF"], corpo: "gota", detalhes: ["gelo", "brilho"] },
  { id: "gosma-rei", nome: "Rei Gosma", grupo: "Gosminhas", c: ["#22D3EE", "#CFFAFE"], corpo: "gota", chapeu: "coroa", detalhes: ["brilho"] },
  { id: "gosma-metal", nome: "Gosma de metal", grupo: "Gosminhas", c: ["#9CA3AF", "#F3F4F6"], corpo: "gota", olhos: "visor", detalhes: ["brilho"] },
  { id: "gosma-roxa", nome: "Gosma roxa sapeca", grupo: "Gosminhas", c: ["#A855F7", "#F3E8FF"], corpo: "gota", detalhes: ["presas", "brilho"] },
  { id: "gosma-mel", nome: "Gosma de mel", grupo: "Gosminhas", c: ["#FBBF24", "#FEF3C7"], corpo: "gota", olhos: "sono", detalhes: ["brilho"] },
  { id: "gosma-maga", nome: "Gosma maga", grupo: "Gosminhas", c: ["#818CF8", "#E0E7FF"], corpo: "gota", chapeu: "mago", detalhes: ["brilho"] },

  // Monstrinhos──────────────────────────────────────────────────────
  { id: "fantasminha-boo", nome: "Bu, o fantasminha", grupo: "Monstrinhos", c: ["#F8FAFC", "#C4B5FD"], corpo: "fantasma", detalhes: ["bochechas"] },
  { id: "fantasma-azul", nome: "Assombro azul", grupo: "Monstrinhos", c: ["#BFDBFE", "#60A5FA"], corpo: "fantasma", olhos: "anime", olho: "#1D4ED8" },
  { id: "cogumelo-cogu", nome: "Cogu, o cogumelo", grupo: "Monstrinhos", c: ["#DC2626", "#FEF3C7"], corpo: "cogumelo", detalhes: ["manchas", "bochechas"] },
  { id: "cogumelo-azul", nome: "Cogumelo da floresta", grupo: "Monstrinhos", c: ["#2563EB", "#E0E7FF"], corpo: "cogumelo", detalhes: ["manchas", "brilho"] },
  { id: "dragao-fagulha", nome: "Fagulha, o dragãozinho", grupo: "Monstrinhos", c: ["#16A34A", "#FDE047"], corpo: "redondo", orelhas: "chifres", detalhes: ["barriga", "asas-morcego", "presas"] },
  { id: "dragao-gelo", nome: "Geada, a dragoa", grupo: "Monstrinhos", c: ["#7DD3FC", "#F0F9FF"], corpo: "redondo", orelhas: "chifres", olhos: "anime", olho: "#0369A1", detalhes: ["barriga", "asas-morcego", "gelo"] },
  { id: "diabinho-pimenta", nome: "Pimenta, o diabinho", grupo: "Monstrinhos", c: ["#EF4444", "#FCA5A5"], corpo: "redondo", orelhas: "chifres", detalhes: ["presas", "cauda"] },
  { id: "vampirinho-conde", nome: "Condinho, o vampiro", grupo: "Monstrinhos", c: PELE.slice(0, 2), corpo: "humano", cabelo: "curto", olho: "#B91C1C", olhos: "anime", detalhes: ["presas", "gola"] },
  { id: "zumbi-fofo", nome: "Zumbizinho fofo", grupo: "Monstrinhos", c: ["#86EFAC", "#4B5563", "#1F2937"], corpo: "humano", cabelo: "espetado", detalhes: ["cicatriz"] },
  { id: "yeti-neve", nome: "Neve, o yeti", grupo: "Monstrinhos", c: ["#F1F5F9", "#93C5FD"], corpo: "redondo", orelhas: "urso", detalhes: ["presas", "barriga"] },
  { id: "ciclope-caramelo", nome: "Caramelão, o ciclope", grupo: "Monstrinhos", c: ["#FB923C", "#7C2D12"], corpo: "redondo", olhos: "ciclope", olho: "#15803D", orelhas: "chifres" },
  { id: "alien-verdinho", nome: "Verdinho, o alien", grupo: "Monstrinhos", c: ["#84CC16", "#ECFCCB"], corpo: "oval", orelhas: "antenas", olhos: "anime", olho: "#111827" },
  { id: "bicho-papao", nome: "Papão roxo", grupo: "Monstrinhos", c: ["#7C3AED", "#DDD6FE"], corpo: "redondo", orelhas: "chifres", olhos: "ciclope", olho: "#F59E0B", detalhes: ["presas"] },
  { id: "abobora-assombrada", nome: "Abobrinha assombrada", grupo: "Monstrinhos", c: ["#F97316", "#166534"], corpo: "redondo", orelhas: "broto", detalhes: ["listras", "presas"] },

  // Fantasia─────────────────────────────────────────────────────────
  { id: "mago-estrela", nome: "Estrelo, o mago", grupo: "Fantasia", c: [PELE[0], "#4338CA", "#E5E7EB"], corpo: "humano", chapeu: "mago", detalhes: ["barba"] },
  { id: "bruxinha-lua", nome: "Luna, a bruxinha", grupo: "Fantasia", c: [PELE[1], "#6D28D9", "#7C2D12"], corpo: "humano", cabelo: "longo", chapeu: "bruxa", olhos: "anime", olho: "#7C3AED" },
  { id: "cavaleiro-aco", nome: "Sir Aço", grupo: "Fantasia", c: ["#CBD5E1", "#B91C1C"], corpo: "humano", chapeu: "capacete", olhos: "visor", detalhes: ["espada"] },
  { id: "elfa-floresta", nome: "Folha, a elfa", grupo: "Fantasia", c: [PELE[0], "#15803D", "#FDE68A"], corpo: "humano", cabelo: "longo", orelhas: "elfo", olhos: "anime", olho: "#16A34A", detalhes: ["arco"] },
  { id: "fada-brilho", nome: "Brilho, a fada", grupo: "Fantasia", c: [PELE[1], "#F472B6", "#FDE047"], corpo: "humano", cabelo: "coque", olhos: "anime", olho: "#DB2777", detalhes: ["asas-fada", "brilho"] },
  { id: "anao-barba", nome: "Barbão, o anão", grupo: "Fantasia", c: [PELE[2], "#92400E", "#B45309"], corpo: "humano", chapeu: "viking", detalhes: ["barba", "nariz"] },
  { id: "princesa-coroa", nome: "Princesa Aurélia", grupo: "Fantasia", c: [PELE[0], "#EC4899", "#FBBF24"], corpo: "humano", cabelo: "longo", chapeu: "tiara", olhos: "anime", olho: "#2563EB" },
  { id: "rei-coroa", nome: "Rei Bonachão", grupo: "Fantasia", c: [PELE[1], "#B91C1C", "#E5E7EB"], corpo: "humano", chapeu: "coroa", detalhes: ["barba", "gola"] },
  { id: "pirata-maremoto", nome: "Capitã Maremoto", grupo: "Fantasia", c: [PELE[2], "#1E3A8A", "#111827"], corpo: "humano", cabelo: "longo", chapeu: "pirata", detalhes: ["tapa-olho"] },
  { id: "unicornio-sonho", nome: "Sonho, o unicórnio", grupo: "Fantasia", c: ["#FDF4FF", "#C084FC"], corpo: "redondo", orelhas: "cachorro", detalhes: ["chifre-unicornio", "bochechas"] },
  { id: "fenix-chama", nome: "Chama, a fênix", grupo: "Fantasia", c: ["#F97316", "#FDE047"], corpo: "oval", orelhas: "penacho", detalhes: ["bico", "chamas", "asas"] },
  { id: "anjo-aureola", nome: "Anjinho", grupo: "Fantasia", c: [PELE[0], "#F8FAFC", "#FDE68A"], corpo: "humano", cabelo: "curto", chapeu: "aureola", detalhes: ["asas-fada"] },
  { id: "paladina-luz", nome: "Paladina da luz", grupo: "Fantasia", c: [PELE[3], "#FBBF24", "#111827"], corpo: "humano", cabelo: "chanel", chapeu: "tiara", olhos: "anime", olho: "#B45309", detalhes: ["espada"] },

  // Anime e games────────────────────────────────────────────────────
  { id: "cantora-virtual-rosa", nome: "Harmonia, a cantora rosa", grupo: "Anime e games", c: [PELE[0], "#1F2937", "#F472B6"], corpo: "humano", cabelo: "chiquinhas", chapeu: "fones", olhos: "anime", olho: "#BE185D", detalhes: ["microfone"] },
  { id: "lutador-espetado", nome: "Raio, o lutador", grupo: "Anime e games", c: [PELE[1], "#EA580C", "#111827"], corpo: "humano", cabelo: "espetado", olhos: "anime", olho: "#111827", detalhes: ["faixa"] },
  { id: "ninja-sombra", nome: "Sombra, o ninja", grupo: "Anime e games", c: [PELE[1], "#1F2937", "#111827"], corpo: "humano", cabelo: "espetado", chapeu: "bandana", detalhes: ["mascara-ninja"] },
  { id: "ninja-raposa", nome: "Kitsu, a ninja raposa", grupo: "Anime e games", c: [PELE[0], "#EA580C", "#FB923C"], corpo: "humano", cabelo: "curto", orelhas: "raposa", chapeu: "bandana", olhos: "anime", olho: "#B45309" },
  { id: "samurai-ronin", nome: "Kenji, o samurai", grupo: "Anime e games", c: [PELE[1], "#7F1D1D", "#111827"], corpo: "humano", cabelo: "coque", chapeu: "samurai", detalhes: ["espada", "cicatriz"] },
  { id: "garota-magica", nome: "Estrela Mágica", grupo: "Anime e games", c: [PELE[0], "#F472B6", "#FDE047"], corpo: "humano", cabelo: "chiquinhas", olhos: "anime", olho: "#DB2777", detalhes: ["estrela", "brilho"] },
  { id: "espadachim-azul", nome: "Azur, o espadachim", grupo: "Anime e games", c: [PELE[1], "#1D4ED8", "#1E3A8A"], corpo: "humano", cabelo: "espetado", olhos: "anime", olho: "#1D4ED8", detalhes: ["espada", "cachecol"] },
  { id: "idol-estrela", nome: "Idol Lumi", grupo: "Anime e games", c: [PELE[0], "#A855F7", "#FDE68A"], corpo: "humano", cabelo: "chanel", chapeu: "tiara", olhos: "anime", olho: "#7C3AED", detalhes: ["microfone", "brilho"] },
  { id: "piloto-mecha", nome: "Piloto Kaze", grupo: "Anime e games", c: [PELE[2], "#E11D48", "#111827"], corpo: "humano", cabelo: "curto", chapeu: "fones", olhos: "anime", olho: "#E11D48" },
  { id: "gamer-headset", nome: "Pixel, a gamer", grupo: "Anime e games", c: [PELE[1], "#22C55E", "#7C3AED"], corpo: "humano", cabelo: "chanel", chapeu: "fones", olhos: "anime", olho: "#16A34A" },
  { id: "arqueira-vento", nome: "Brisa, a arqueira", grupo: "Anime e games", c: [PELE[3], "#0F766E", "#111827"], corpo: "humano", cabelo: "longo", olhos: "anime", olho: "#0F766E", detalhes: ["arco"] },
  { id: "monge-kungfu", nome: "Mestre Bambu", grupo: "Anime e games", c: [PELE[2], "#F59E0B"], corpo: "humano", olhos: "sono", detalhes: ["barba"] },
  { id: "detetive-oculos", nome: "Detetive Lupa", grupo: "Anime e games", c: [PELE[0], "#1E3A8A", "#111827"], corpo: "humano", cabelo: "curto", chapeu: "detetive", olhos: "oculos", detalhes: ["gravata"] },
  { id: "cacadora-dragoes", nome: "Rubra, caçadora de dragões", grupo: "Anime e games", c: [PELE[1], "#991B1B", "#DC2626"], corpo: "humano", cabelo: "moicano", olhos: "anime", olho: "#B91C1C", detalhes: ["espada", "cicatriz"] },
  { id: "heroi-capa", nome: "Capitão Vento", grupo: "Anime e games", c: [PELE[2], "#2563EB", "#111827"], corpo: "humano", cabelo: "espetado", olhos: "anime", olho: "#1D4ED8", detalhes: ["gola", "estrela"] },
  { id: "pixel-8bit", nome: "Herói 8 bits", grupo: "Anime e games", c: ["#FDE68A", "#DC2626", "#7C2D12"], corpo: "caixa", cabelo: "curto", chapeu: "bone", olhos: "led" },

  // Sci-fi───────────────────────────────────────────────────────────
  { id: "astronauta-orbita", nome: "Órbita, a astronauta", grupo: "Sci-fi", c: [PELE[1], "#F8FAFC", "#7C2D12"], corpo: "humano", cabelo: "curto", chapeu: "capacete" },
  { id: "cyborg-neon", nome: "Neon, o ciborgue", grupo: "Sci-fi", c: [PELE[0], "#0F172A", "#E879F9"], corpo: "humano", cabelo: "moicano", olhos: "visor", detalhes: ["brilho"] },
  { id: "alien-cinza", nome: "Cinzento, o visitante", grupo: "Sci-fi", c: ["#9CA3AF", "#4B5563"], corpo: "oval", olhos: "anime", olho: "#000000" },
  { id: "piloto-espacial", nome: "Piloto Nova", grupo: "Sci-fi", c: [PELE[3], "#F97316", "#111827"], corpo: "humano", cabelo: "chanel", chapeu: "fones", olhos: "anime", olho: "#EA580C" },
  { id: "hacker-neon", nome: "Código, a hacker", grupo: "Sci-fi", c: [PELE[1], "#111827", "#22C55E"], corpo: "humano", cabelo: "chanel", olhos: "oculos", detalhes: ["brilho"] },
  { id: "explorador-marte", nome: "Rubro, o explorador", grupo: "Sci-fi", c: ["#F8FAFC", "#DC2626"], corpo: "redondo", chapeu: "capacete", olhos: "visor" },
  { id: "androide-cromo", nome: "Cromo", grupo: "Sci-fi", c: ["#E5E7EB", "#3B82F6"], corpo: "humano", olhos: "led", detalhes: ["faixa"] },
  { id: "viajante-tempo", nome: "Viajante do tempo", grupo: "Sci-fi", c: [PELE[0], "#78350F", "#E5E7EB"], corpo: "humano", cabelo: "espetado", olhos: "oculos", detalhes: ["cachecol"] },
  { id: "polvo-espacial", nome: "Polvo das estrelas", grupo: "Sci-fi", c: ["#8B5CF6", "#DDD6FE"], corpo: "redondo", chapeu: "capacete", detalhes: ["tentaculos"] },

  // Comidinhas───────────────────────────────────────────────────────
  { id: "pao-de-queijo", nome: "Pão de queijo", grupo: "Comidinhas", c: ["#FCD34D", "#F59E0B"], corpo: "redondo", detalhes: ["manchas", "bochechas"] },
  { id: "brigadeiro", nome: "Brigadeiro", grupo: "Comidinhas", c: ["#5B341C", "#FDE68A"], corpo: "redondo", detalhes: ["granulado", "bochechas"] },
  { id: "coxinha", nome: "Coxinha", grupo: "Comidinhas", c: ["#D97706", "#FDE68A"], corpo: "gota", detalhes: ["bochechas"] },
  { id: "abacaxi-tropical", nome: "Abacaxi tropical", grupo: "Comidinhas", c: ["#FACC15", "#16A34A"], corpo: "oval", orelhas: "broto", detalhes: ["listras"] },
  { id: "cafezinho", nome: "Cafezinho", grupo: "Comidinhas", c: ["#F8FAFC", "#78350F"], corpo: "caixa", detalhes: ["xicara"] },
  { id: "sorvete-casquinha", nome: "Casquinha", grupo: "Comidinhas", c: ["#F9A8D4", "#D97706"], corpo: "redondo", detalhes: ["granulado"] },
  { id: "melancia", nome: "Melancia", grupo: "Comidinhas", c: ["#F43F5E", "#16A34A"], corpo: "redondo", detalhes: ["manchas", "faixa"] },

  // Brasil e escritório──────────────────────────────────────────────
  { id: "contadora-calculadora", nome: "Contadora Cleo", grupo: "Brasil e escritório", c: [PELE[2], "#7C3AED", "#111827"], corpo: "humano", cabelo: "coque", olhos: "oculos", detalhes: ["calculadora"] },
  { id: "contador-gravata", nome: "Contador Beto", grupo: "Brasil e escritório", c: [PELE[1], "#1E3A8A", "#4B5563"], corpo: "humano", cabelo: "curto", detalhes: ["gravata", "calculadora"] },
  { id: "mico-leao", nome: "Mico-leão-dourado", grupo: "Brasil e escritório", c: ["#F59E0B", "#7C2D12"], corpo: "redondo", orelhas: "penacho", detalhes: ["focinho"] },
  { id: "arara-azul", nome: "Arara-azul", grupo: "Brasil e escritório", c: ["#2563EB", "#FACC15"], corpo: "oval", orelhas: "penacho", detalhes: ["bico"] },
  { id: "onca-pintada", nome: "Onça-pintada", grupo: "Brasil e escritório", c: ["#F59E0B", "#1F2937"], corpo: "redondo", orelhas: "urso", detalhes: ["manchas", "bigodes"] },
  { id: "boto-rosa", nome: "Boto-cor-de-rosa", grupo: "Brasil e escritório", c: ["#F9A8D4", "#FDF2F8"], corpo: "oval", orelhas: "barbatanas", detalhes: ["barriga", "bochechas"] },
  { id: "tucano-bico", nome: "Tucano", grupo: "Brasil e escritório", c: ["#18181B", "#F97316"], corpo: "oval", detalhes: ["bico", "barriga"] },
  { id: "saci-redemoinho", nome: "Redemoinho, o travesso", grupo: "Brasil e escritório", c: [PELE[3], "#DC2626"], corpo: "humano", chapeu: "bone", detalhes: ["bochechas"] },
  { id: "jogador-camisa-10", nome: "Camisa 10", grupo: "Brasil e escritório", c: [PELE[2], "#FACC15", "#111827"], corpo: "humano", cabelo: "curto", detalhes: ["faixa"] },
];


const tom = (cor, k) => {
  const m = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(cor ?? "");
  if (!m) return cor;
  const hex =
    m[1].length === 3
      ? m[1]
          .split("")
          .map((x) => x + x)
          .join("")
      : m[1];
  const v = [0, 2, 4].map((i) => parseInt(hex.slice(i, i + 2), 16));
  const r = v.map((x) => Math.round(k >= 0 ? x + (255 - x) * k : x * (1 + k)));
  return `#${r.map((x) => Math.max(0, Math.min(255, x)).toString(16).padStart(2, "0")).join("")}`;
};
const SINAL = {
  pensando: "?",
  esperando: "!",
  aviso: "!",
  concluido: "✓",
  feliz: "✓",
  erro: "×",
  travado: "×",
};
const ESCURO = "#1F1B24";
const BRANCO = "#FFFFFF";
const ROSTO = {
  redondo: [24, 27],
  gota: [24, 30],
  caixa: [24, 27],
  fantasma: [24, 26],
  cogumelo: [24, 31],
  humano: [24, 26],
  oval: [24, 27],
};
const Desenho = ({ a, tamanho, estado, animado, className }) => {
  const id = String(++desenhos);
  const [c1, c2, c3] = a.c;
  const cabeloCor = c3 ?? ESCURO;
  const d = new Set(a.detalhes ?? []);
  const [fx, fy] = ROSTO[a.corpo];
  const mexendo =
    animado && (estado === "trabalhando" || estado === "pensando" || estado === "falando" || estado === "acenando");
  const sinal = SINAL[estado] ?? "";
  const roupa = a.corpo === "humano" ? c2 : tom(c1, -0.08);
  const pe = tom(a.corpo === "humano" ? c2 : c1, -0.3);
  return h(
    "svg",
    {
      className: `avg chibi chibi--${estado}${mexendo ? " avg--mexendo" : ""}${animado ? " chibi--vivo" : " avg--parado"} ${className}`,
      width: tamanho,
      height: tamanho,
      viewBox: "0 0 48 48",
      "aria-hidden": "true",
      focusable: "false",
    },
    h(
      "defs",
      null,
      h(
        "radialGradient",
        { id: `luz${id}`, cx: ".35", cy: ".28", r: ".75" },
        h("stop", { offset: "0", stopColor: BRANCO, stopOpacity: ".55" }),
        h("stop", { offset: ".45", stopColor: BRANCO, stopOpacity: ".12" }),
        h("stop", { offset: "1", stopColor: BRANCO, stopOpacity: "0" }),
      ),
      h(
        "linearGradient",
        { id: `vol${id}`, x1: "0", y1: "0", x2: "0", y2: "1" },
        h("stop", { offset: "0", stopColor: tom(c1, 0.18) }),
        h("stop", { offset: ".55", stopColor: c1 }),
        h("stop", { offset: "1", stopColor: tom(c1, -0.22) }),
      ),
      h(
        "linearGradient",
        { id: `roupa${id}`, x1: "0", y1: "0", x2: "0", y2: "1" },
        h("stop", { offset: "0", stopColor: tom(roupa, 0.15) }),
        h("stop", { offset: "1", stopColor: tom(roupa, -0.2) }),
      ),
    ),
    h("ellipse", {
      className: "chibi__sombra",
      cx: "24",
      cy: "46.4",
      rx: "7",
      ry: "1.4",
      fill: "#000",
      opacity: ".18",
    }),
    h(
      "g",
      { className: "chibi__pulo" },
      h(
        "g",
        { className: "chibi__corpinho" },
        h("ellipse", { cx: "21", cy: "45", rx: "2.4", ry: "1.5", fill: pe }),
        h("ellipse", { cx: "27", cy: "45", rx: "2.4", ry: "1.5", fill: pe }),
        h("path", {
          d: "M19 44.2 Q18.4 36 24 35.4 Q29.6 36 29 44.2 Q24 45.4 19 44.2 Z",
          fill: `url(#roupa${id})`,
          stroke: tom(roupa, -0.45),
          strokeOpacity: ".5",
          strokeWidth: ".7",
        }),
        h("ellipse", { cx: "24", cy: "40.8", rx: "2.4", ry: "2", fill: BRANCO, opacity: ".25" }),
        h(
          "g",
          { className: "chibi__braco-e" },
          h("ellipse", {
            cx: "18.2",
            cy: "39.6",
            rx: "1.5",
            ry: "2.3",
            fill: tom(roupa, -0.05),
            stroke: tom(roupa, -0.45),
            strokeOpacity: ".5",
            strokeWidth: ".6",
          }),
        ),
        h(
          "g",
          { className: "chibi__braco-d" },
          h("ellipse", {
            cx: "29.8",
            cy: "39.6",
            rx: "1.5",
            ry: "2.3",
            fill: tom(roupa, -0.05),
            stroke: tom(roupa, -0.45),
            strokeOpacity: ".5",
            strokeWidth: ".6",
          }),
        ),
      ),
      h(
        "g",
        { className: "chibi__cabeca" },
        h(
          "g",
          { transform: "translate(4.3 -2.4) scale(0.82)" },
          h(
            "g",
            { className: "avg__corpo" },
            d.has("asas") && h(Asas, { cor: c2 }),
            d.has("asas-fada") && h(AsasDeFada, { cor: c2 }),
            d.has("asas-morcego") && h(AsasDeMorcego, { cor: c1 }),
            d.has("cauda") &&
              h("path", {
                d: "M36 38 Q44 40 42 32 l2 -2 -4 0 z",
                fill: c1,
                stroke: ESCURO,
                strokeOpacity: ".3",
                strokeWidth: ".6",
              }),
            a.cabelo && h(CabeloAtras, { tipo: a.cabelo, cor: cabeloCor }),
            a.orelhas && h(Orelhas, { tipo: a.orelhas, c1, c2, atras: true }),
            h(Corpo, { a, c1, c2, vol: `url(#vol${id})` }),
            h("path", { d: contornoDoCorpo(a.corpo), fill: `url(#luz${id})`, pointerEvents: "none" }),
            h(Padroes, { d, a, c1, c2 }),
            a.orelhas && h(Orelhas, { tipo: a.orelhas, c1, c2 }),
            h(Rosto, { a, d, estado, fx, fy, c1, c2 }),
            a.cabelo && h(CabeloNaFrente, { tipo: a.cabelo, cor: cabeloCor }),
            a.chapeu && h(Chapeu, { tipo: a.chapeu, c1, c2, cabelo: cabeloCor }),
            h(Acessorios, { d, c1, c2 }),
          ),
        ),
      ),
    ),
    (estado === "concluido" || estado === "feliz") &&
      animado &&
      h(
        "g",
        { className: "chibi__brilhos", fill: "#FDE047" },
        h("path", { d: "M7 14 l1 2.4 2.4 1 -2.4 1 -1 2.4 -1 -2.4 -2.4 -1 2.4 -1 z" }),
        h("path", { d: "M41 22 l.8 1.8 1.8 .8 -1.8 .8 -.8 1.8 -.8 -1.8 -1.8 -.8 1.8 -.8 z" }),
        h("path", { d: "M10 32 l.6 1.4 1.4 .6 -1.4 .6 -.6 1.4 -.6 -1.4 -1.4 -.6 1.4 -.6 z" }),
      ),
    estado === "dormindo" && h("text", { x: "38", y: "12", fontSize: "8", fontWeight: "700", fill: "#6B7280" }, "z"),
    sinal &&
      h(
        "g",
        null,
        h("circle", {
          cx: "40",
          cy: "8",
          r: "6",
          fill: sinal === "×" ? "#DC2626" : sinal === "✓" ? "#16A34A" : "#F59E0B",
        }),
        h("text", { x: "40", y: "10.8", textAnchor: "middle", fontSize: "8", fontWeight: "800", fill: BRANCO }, sinal),
      ),
  );
};
const LINHA = { stroke: ESCURO, strokeOpacity: 0.35, strokeWidth: 0.8 };
const contornoDoCorpo = (corpo) => {
  switch (corpo) {
    case "gota":
      return "M24 9 C31 17 39 24 39 32 C39 40 32 43 24 43 C16 43 9 40 9 32 C9 24 17 17 24 9 Z";
    case "caixa":
      return "M10 18 Q10 13 15 13 H33 Q38 13 38 18 V37 Q38 42 33 42 H15 Q10 42 10 37 Z";
    case "fantasma":
      return "M10 28 A14 14 0 0 1 38 28 V42 L33.3 39 28.7 42 24 39 19.3 42 14.7 39 10 42 Z";
    case "cogumelo":
      return "M15 24 H33 V38 Q33 43 28 43 H20 Q15 43 15 38 Z";
    case "humano":
      return "M11 25 A13 13 0 1 1 37 25 A13 13 0 1 1 11 25 Z";
    case "oval":
      return "M11 28 A13 15 0 1 1 37 28 A13 15 0 1 1 11 28 Z";
    default:
      return "M10 28 A14 14 0 1 1 38 28 A14 14 0 1 1 10 28 Z";
  }
};
const Corpo = ({ a, c1, c2, vol }) => {
  const linha = { stroke: tom(c1, -0.5), strokeOpacity: 0.55, strokeWidth: 0.9 };
  if (a.corpo === "humano") {
    return h("path", { d: contornoDoCorpo("humano"), fill: vol, ...linha });
  }
  if (a.corpo === "cogumelo") {
    return h(
      Frag,
      null,
      h("path", { d: contornoDoCorpo("cogumelo"), fill: c2, ...LINHA }),
      h("path", { d: "M6 24 Q6 7 24 7 Q42 7 42 24 Q42 26 39 26 H9 Q6 26 6 24 Z", fill: vol, ...linha }),
    );
  }
  return h("path", { d: contornoDoCorpo(a.corpo), fill: vol, ...linha });
};
const Padroes = ({ d, a, c2 }) => {
  const cogumelo = a.corpo === "cogumelo";
  return h(
    Frag,
    null,
    d.has("barriga") && h("ellipse", { cx: "24", cy: "36", rx: "8", ry: "6", fill: c2, opacity: ".9" }),
    d.has("manchas") &&
      (cogumelo
        ? h(
            "g",
            { fill: c2 },
            h("circle", { cx: "15", cy: "16", r: "3" }),
            h("circle", { cx: "27", cy: "12", r: "2.4" }),
            h("circle", { cx: "34", cy: "19", r: "2.6" }),
          )
        : h(
            "g",
            { fill: c2, opacity: ".85" },
            h("circle", { cx: "15", cy: "20", r: "2.4" }),
            h("circle", { cx: "33", cy: "22", r: "2" }),
            h("circle", { cx: "30", cy: "38", r: "2.2" }),
            h("circle", { cx: "17", cy: "37", r: "1.6" }),
          )),
    d.has("listras") &&
      h(
        "g",
        { stroke: c2, strokeWidth: "2.6", strokeLinecap: "round", opacity: ".85", fill: "none" },
        h("path", { d: "M12 34 Q24 37 36 34" }),
        h("path", { d: "M14 39 Q24 42 34 39" }),
        h("path", { d: "M13 19 Q24 16 35 19" }),
      ),
    d.has("casca") && h("path", { d: "M24 14 V42", stroke: c2, strokeWidth: "1.4", opacity: ".8" }),
    d.has("granulado") &&
      h(
        "g",
        { stroke: c2, strokeWidth: "1.3", strokeLinecap: "round" },
        h("path", { d: "M15 17 l2 1" }),
        h("path", { d: "M22 14 l1 2" }),
        h("path", { d: "M30 16 l2 -1" }),
        h("path", { d: "M34 22 l1 2" }),
        h("path", { d: "M13 23 l1 2" }),
      ),
    d.has("faixa") &&
      h("rect", {
        x: a.corpo === "humano" ? 13 : 10,
        y: a.corpo === "humano" ? 41 : 35,
        width: a.corpo === "humano" ? 22 : 28,
        height: "2.6",
        fill: c2,
        opacity: ".9",
      }),
    d.has("chamas") &&
      h(
        "g",
        { fill: "#FDE047", opacity: ".9" },
        h("path", { d: "M16 14 q-2 -5 2 -8 q0 4 3 5 z" }),
        h("path", { d: "M30 13 q-1 -5 3 -7 q-1 4 2 6 z" }),
      ),
    d.has("gelo") &&
      h(
        "g",
        { fill: BRANCO, opacity: ".85" },
        h("path", { d: "M14 18 l2 -4 2 4 z" }),
        h("path", { d: "M31 16 l2 -4 2 4 z" }),
      ),
  );
};
const Orelhas = ({ tipo, c1, c2, atras }) => {
  const naFrente = tipo === "cachorro";
  if (!!atras === naFrente) return null;
  switch (tipo) {
    case "gato":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M11 22 L13 8 L22 15 Z", fill: c1 }),
        h("path", { d: "M37 22 L35 8 L26 15 Z", fill: c1 }),
        h("path", { d: "M14 18 L14.5 11 L19 15 Z", fill: c2, stroke: "none" }),
        h("path", { d: "M34 18 L33.5 11 L29 15 Z", fill: c2, stroke: "none" }),
      );
    case "raposa":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M10 24 L11 5 L23 15 Z", fill: c1 }),
        h("path", { d: "M38 24 L37 5 L25 15 Z", fill: c1 }),
        h("path", { d: "M13 18 L13 10 L19 15 Z", fill: c2, stroke: "none" }),
        h("path", { d: "M35 18 L35 10 L29 15 Z", fill: c2, stroke: "none" }),
      );
    case "urso":
      return h(
        "g",
        { ...LINHA },
        h("circle", { cx: "13", cy: "15", r: "5", fill: c1 }),
        h("circle", { cx: "35", cy: "15", r: "5", fill: c1 }),
        h("circle", { cx: "13", cy: "15", r: "2.4", fill: c2, stroke: "none" }),
        h("circle", { cx: "35", cy: "15", r: "2.4", fill: c2, stroke: "none" }),
      );
    case "coelho":
      return h(
        "g",
        { ...LINHA },
        h("ellipse", { cx: "17", cy: "8", rx: "3.6", ry: "9", fill: c1 }),
        h("ellipse", { cx: "31", cy: "8", rx: "3.6", ry: "9", fill: c1 }),
        h("ellipse", { cx: "17", cy: "9", rx: "1.6", ry: "6", fill: c2, stroke: "none" }),
        h("ellipse", { cx: "31", cy: "9", rx: "1.6", ry: "6", fill: c2, stroke: "none" }),
      );
    case "cachorro":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M12 17 Q6 20 8 31 Q12 32 14 25 Z", fill: c2 }),
        h("path", { d: "M36 17 Q42 20 40 31 Q36 32 34 25 Z", fill: c2 }),
      );
    case "antenas":
      return h(
        "g",
        { fill: "none", stroke: ESCURO, strokeWidth: "1.4", strokeLinecap: "round" },
        h("path", { d: "M19 15 Q16 7 12 4" }),
        h("path", { d: "M29 15 Q32 7 36 4" }),
        h("circle", { cx: "12", cy: "4", r: "1.8", fill: c2, stroke: "none" }),
        h("circle", { cx: "36", cy: "4", r: "1.8", fill: c2, stroke: "none" }),
      );
    case "chifres":
      return h(
        "g",
        { fill: "#F5F0E6", ...LINHA },
        h("path", { d: "M15 17 Q10 10 13 5 Q16 10 19 14 Z" }),
        h("path", { d: "M33 17 Q38 10 35 5 Q32 10 29 14 Z" }),
      );
    case "antena-robo":
      return h(
        "g",
        null,
        h("line", { x1: "24", y1: "13", x2: "24", y2: "6", stroke: ESCURO, strokeWidth: "1.4" }),
        h("circle", { cx: "24", cy: "5", r: "2.4", fill: c2 }),
      );
    case "broto":
      return h(
        "g",
        { fill: "#16A34A" },
        h("path", { d: "M24 12 Q18 4 14 7 Q18 12 24 12 Z" }),
        h("path", { d: "M24 12 Q30 4 34 7 Q30 12 24 12 Z" }),
        h("path", { d: "M24 12 Q24 3 24 2 Q26 7 24 12 Z" }),
      );
    case "barbatanas":
      return h(
        "g",
        { fill: c2, ...LINHA },
        h("path", { d: "M24 13 Q30 5 34 9 Q30 12 28 15 Z" }),
        h("path", { d: "M9 30 Q3 26 4 34 Z" }),
        h("path", { d: "M39 30 Q45 26 44 34 Z" }),
      );
    case "penacho":
      return h(
        "g",
        { fill: c2, ...LINHA },
        h("path", { d: "M20 14 Q17 5 21 3 Q22 9 24 13 Z" }),
        h("path", { d: "M24 13 Q24 3 28 2 Q27 8 27 14 Z" }),
      );
    case "elfo":
      return h(
        "g",
        { fill: c1, ...LINHA },
        h("path", { d: "M12 25 L3 18 L12 21 Z" }),
        h("path", { d: "M36 25 L45 18 L36 21 Z" }),
      );
    case "morcego":
      return h(
        "g",
        { fill: c1, ...LINHA },
        h("path", { d: "M12 20 L9 5 L20 14 Z" }),
        h("path", { d: "M36 20 L39 5 L28 14 Z" }),
      );
    default:
      return null;
  }
};
const Rosto = ({ a, d, estado, fx, fy, c2 }) => {
  const ex = 5.2;
  const olho = a.olho ?? ESCURO;
  const fechado = estado === "dormindo" || a.olhos === "sono";
  const feliz = estado === "feliz" || estado === "concluido" || estado === "acenando";
  const erro = estado === "erro" || estado === "travado";
  const estilo = a.olhos ?? "bolinha";
  const olhos = () => {
    if (erro) {
      return h(
        "g",
        { stroke: ESCURO, strokeWidth: "1.5", strokeLinecap: "round" },
        [-ex, ex].map((k) =>
          h(
            "g",
            null,
            h("path", { d: `M${fx + k - 2} ${fy - 2} l4 4` }),
            h("path", { d: `M${fx + k + 2} ${fy - 2} l-4 4` }),
          ),
        ),
      );
    }
    if (fechado) {
      return h(
        "g",
        { stroke: ESCURO, strokeWidth: "1.4", strokeLinecap: "round", fill: "none" },
        [-ex, ex].map((k) =>
          h("path", { d: `M${fx + k - 2.4} ${fy} Q${fx + k} ${fy + 1.8} ${fx + k + 2.4} ${fy}` }),
        ),
      );
    }
    if (feliz && estilo !== "visor" && estilo !== "mascara") {
      return h(
        "g",
        { stroke: ESCURO, strokeWidth: "1.5", strokeLinecap: "round", fill: "none" },
        [-ex, ex].map((k) =>
          h("path", { d: `M${fx + k - 2.4} ${fy + 1} Q${fx + k} ${fy - 2.2} ${fx + k + 2.4} ${fy + 1}` }),
        ),
      );
    }
    switch (estilo) {
      case "anime":
        return h(
          "g",
          { className: "avg__olhos" },
          [-ex, ex].map((k) =>
            h(
              "g",
              null,
              h("ellipse", { cx: fx + k, cy: fy, rx: "2.7", ry: "3.6", fill: BRANCO }),
              h("ellipse", { cx: fx + k, cy: fy + 0.4, rx: "2.2", ry: "3.1", fill: olho }),
              h("ellipse", { cx: fx + k, cy: fy + 0.8, rx: "1.1", ry: "1.7", fill: ESCURO, opacity: ".6" }),
              h("circle", { cx: fx + k - 0.9, cy: fy - 1.3, r: "0.9", fill: BRANCO }),
            ),
          ),
        );
      case "mascara":
        return h(
          "g",
          null,
          h("path", {
            d: `M${fx - 10} ${fy - 2} Q${fx - 9} ${fy - 9} ${fx} ${fy - 8} Q${fx + 9} ${fy - 9} ${fx + 10} ${fy - 2} Q${fx + 8} ${fy + 7} ${fx} ${fy + 7} Q${fx - 8} ${fy + 7} ${fx - 10} ${fy - 2} Z`,
            fill: "#F4F1EA",
          }),
          h(
            "g",
            { className: "avg__olhos", fill: "#0B0A12" },
            h("ellipse", { cx: fx - 4.2, cy: fy, rx: "2.5", ry: feliz ? 1.2 : 3.6 }),
            h("ellipse", { cx: fx + 4.2, cy: fy, rx: "2.5", ry: feliz ? 1.2 : 3.6 }),
          ),
        );
      case "visor":
        return h(
          "g",
          null,
          h("rect", { x: fx - 10, y: fy - 3.6, width: "20", height: "7.2", rx: "3.6", fill: "#0F172A" }),
          h("rect", {
            className: "avg__visor",
            x: fx - 7,
            y: fy - 0.8,
            width: feliz ? 14 : 6,
            height: "1.6",
            rx: ".8",
            fill: c2,
          }),
        );
      case "ciclope":
        return h(
          "g",
          { className: "avg__olhos" },
          h("circle", { cx: fx, cy: fy, r: "5.4", fill: BRANCO, ...LINHA }),
          h("circle", { cx: fx, cy: fy + 0.4, r: "3.2", fill: olho }),
          h("circle", { cx: fx, cy: fy + 0.4, r: "1.5", fill: ESCURO }),
          h("circle", { cx: fx - 1.3, cy: fy - 1.4, r: "1", fill: BRANCO }),
        );
      case "led":
        return h(
          "g",
          { className: "avg__olhos", fill: c2 },
          [-ex, ex].map((k) => h("rect", { x: fx + k - 2, y: fy - 2, width: "4", height: "4", rx: "1" })),
        );
      case "oculos":
        return h(
          "g",
          null,
          h(
            "g",
            { className: "avg__olhos", fill: ESCURO },
            [-ex, ex].map((k) => h("circle", { cx: fx + k, cy: fy, r: "1.6" })),
          ),
          h(
            "g",
            { fill: "none", stroke: ESCURO, strokeWidth: "1.1" },
            h("circle", { cx: fx - ex, cy: fy, r: "3.6" }),
            h("circle", { cx: fx + ex, cy: fy, r: "3.6" }),
            h("path", { d: `M${fx - 1.6} ${fy} H${fx + 1.6}` }),
          ),
        );
      default:
        return h(
          "g",
          { className: "avg__olhos" },
          [-ex, ex].map((k) =>
            h(
              "g",
              null,
              h("ellipse", { cx: fx + k, cy: fy, rx: "2.5", ry: "2.9", fill: olho }),
              h("circle", { cx: fx + k - 0.8, cy: fy - 1, r: ".95", fill: BRANCO }),
              h("circle", { cx: fx + k + 0.9, cy: fy + 1.1, r: ".45", fill: BRANCO, opacity: ".85" }),
            ),
          ),
        );
    }
  };
  const by = fy + 5.5;
  const boca = () => {
    if (d.has("bico"))
      return h("path", {
        d: `M${fx - 2.6} ${by - 1.6} L${fx + 2.6} ${by - 1.6} L${fx} ${by + 1.8} Z`,
        fill: "#F59E0B",
        ...LINHA,
      });
    if (d.has("mascara-ninja")) return null;
    if (erro)
      return h("path", {
        d: `M${fx - 3} ${by} q1.5 -1.4 3 0 q1.5 1.4 3 0`,
        fill: "none",
        stroke: ESCURO,
        strokeWidth: "1.1",
        strokeLinecap: "round",
      });
    if (estado === "falando") return h("ellipse", { cx: fx, cy: by, rx: "1.8", ry: "1.4", fill: ESCURO });
    if (estado === "pensando")
      return h("path", {
        d: `M${fx - 1.6} ${by} H${fx + 1.6}`,
        stroke: ESCURO,
        strokeWidth: "1.1",
        strokeLinecap: "round",
      });
    return h("path", {
      d: `M${fx - 2.4} ${by - 0.4} Q${fx} ${by + (feliz ? 2.6 : 1.6)} ${fx + 2.4} ${by - 0.4}`,
      fill: "none",
      stroke: ESCURO,
      strokeWidth: "1.1",
      strokeLinecap: "round",
    });
  };
  return h(
    "g",
    null,
    d.has("focinho") &&
      h(
        Frag,
        null,
        h("ellipse", { cx: fx, cy: fy + 5, rx: "5", ry: "3.4", fill: BRANCO, opacity: ".75" }),
        h("ellipse", { cx: fx, cy: fy + 3.4, rx: "1.6", ry: "1.1", fill: ESCURO }),
      ),
    d.has("nariz") && h("ellipse", { cx: fx, cy: fy + 3.2, rx: "1.1", ry: ".8", fill: "#F472B6" }),
    !d.has("bochechas") &&
      !erro &&
      estilo !== "visor" &&
      estilo !== "mascara" &&
      estilo !== "led" &&
      h(
        "g",
        { fill: "#FB7185", opacity: ".28" },
        h("ellipse", { cx: fx - 8.2, cy: fy + 3.6, rx: "2", ry: "1.1" }),
        h("ellipse", { cx: fx + 8.2, cy: fy + 3.6, rx: "2", ry: "1.1" }),
      ),
    d.has("bochechas") &&
      h(
        "g",
        { fill: "#F472B6", opacity: ".45" },
        h("ellipse", { cx: fx - 8.5, cy: fy + 3.5, rx: "2.2", ry: "1.3" }),
        h("ellipse", { cx: fx + 8.5, cy: fy + 3.5, rx: "2.2", ry: "1.3" }),
      ),
    olhos(),
    boca(),
    d.has("bigodes") &&
      h(
        "g",
        { stroke: ESCURO, strokeWidth: ".6", strokeOpacity: ".6" },
        h("path", { d: `M${fx - 4} ${fy + 4.4} l-7 -1` }),
        h("path", { d: `M${fx - 4} ${fy + 5.4} l-7 1` }),
        h("path", { d: `M${fx + 4} ${fy + 4.4} l7 -1` }),
        h("path", { d: `M${fx + 4} ${fy + 5.4} l7 1` }),
      ),
    d.has("presas") &&
      !erro &&
      h(
        "g",
        { fill: BRANCO, ...LINHA },
        h("path", { d: `M${fx - 2} ${by + 0.4} l.8 2 .8 -2 z` }),
        h("path", { d: `M${fx + 0.4} ${by + 0.4} l.8 2 .8 -2 z` }),
      ),
    d.has("tapa-olho") &&
      h(
        "g",
        null,
        h("path", { d: `M${fx - 12} ${fy - 6} L${fx + 12} ${fy - 3}`, stroke: ESCURO, strokeWidth: ".9" }),
        h("ellipse", { cx: fx + ex, cy: fy, rx: "3.4", ry: "3", fill: ESCURO }),
      ),
    d.has("cicatriz") &&
      h("path", {
        d: `M${fx - ex - 1} ${fy - 5} l2.4 9`,
        stroke: "#B91C1C",
        strokeWidth: ".9",
        strokeLinecap: "round",
        opacity: ".7",
      }),
    d.has("mascara-ninja") &&
      h("path", {
        d: `M${fx - 12} ${fy + 2.6} Q${fx} ${fy + 4} ${fx + 12} ${fy + 2.6} L${fx + 11} ${fy + 10} Q${fx} ${fy + 13} ${fx - 11} ${fy + 10} Z`,
        fill: c2,
      }),
    d.has("barba") &&
      h("path", {
        d: `M${fx - 10} ${fy + 2} Q${fx - 9} ${fy + 16} ${fx} ${fy + 17} Q${fx + 9} ${fy + 16} ${fx + 10} ${fy + 2} Q${fx + 6} ${fy + 8} ${fx} ${fy + 8} Q${fx - 6} ${fy + 8} ${fx - 10} ${fy + 2} Z`,
        fill: a.c[2] ?? "#E5E7EB",
        ...LINHA,
      }),
  );
};
const CabeloAtras = ({ tipo, cor }) => {
  switch (tipo) {
    case "chiquinhas":
      return h(
        "g",
        { fill: cor, ...LINHA },
        h("path", { d: "M11 18 Q2 22 3 44 Q8 40 9 30 Q10 24 13 22 Z" }),
        h("path", { d: "M37 18 Q46 22 45 44 Q40 40 39 30 Q38 24 35 22 Z" }),
      );
    case "longo":
      return h("path", { d: "M10 24 Q9 44 16 44 H32 Q39 44 38 24 Z", fill: cor, ...LINHA });
    case "chanel":
      return h("path", { d: "M10 24 Q10 36 14 36 H34 Q38 36 38 24 Z", fill: cor, ...LINHA });
    case "coque":
      return h("circle", { cx: "24", cy: "9", r: "5", fill: cor, ...LINHA });
    default:
      return null;
  }
};
const CabeloNaFrente = ({ tipo, cor }) => {
  switch (tipo) {
    case "espetado":
      return h("path", {
        d: "M10 24 L8 14 L14 16 L13 7 L19 12 L21 3 L25 11 L29 3 L31 12 L37 7 L35 16 L41 14 L38 24 Q34 17 24 17 Q14 17 10 24 Z",
        fill: cor,
        ...LINHA,
      });
    case "moicano":
      return h("path", { d: "M20 14 L22 3 L24 9 L26 2 L28 9 L30 4 L28 15 Q24 13 20 14 Z", fill: cor, ...LINHA });
    case "chiquinhas":
      return h(
        "g",
        { ...LINHA },
        h("path", {
          d: "M11 24 Q10 11 24 11 Q38 11 37 24 Q34 18 30 19 L28 16 L26 19 Q21 16 18 19 L16 17 Q12 19 11 24 Z",
          fill: cor,
        }),
        h("circle", { cx: "11", cy: "17", r: "2", fill: "#F472B6" }),
        h("circle", { cx: "37", cy: "17", r: "2", fill: "#F472B6" }),
      );
    default:
      return h("path", {
        d: "M11 24 Q10 11 24 11 Q38 11 37 24 Q34 17 26 18 Q22 15 18 18 Q13 18 11 24 Z",
        fill: cor,
        ...LINHA,
      });
  }
};
const Chapeu = ({ tipo, c2, cabelo }) => {
  switch (tipo) {
    case "mago":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M12 15 Q24 19 36 15 L27 -1 Q24 -3 22 1 Z", fill: c2 }),
        h("path", {
          d: "M24.5 6 l1 2 2 .3 -1.5 1.4 .4 2 -1.9 -1 -1.9 1 .4 -2 -1.5 -1.4 2 -.3 z",
          fill: "#FDE047",
          stroke: "none",
        }),
      );
    case "bruxa":
      return h(
        "g",
        { ...LINHA },
        h("ellipse", { cx: "24", cy: "15", rx: "16", ry: "3", fill: "#1F1B24" }),
        h("path", { d: "M15 15 L26 -2 L33 15 Z", fill: "#1F1B24" }),
        h("rect", { x: "16", y: "11.5", width: "16", height: "2.4", fill: c2, stroke: "none" }),
      );
    case "pirata":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M8 16 Q24 4 40 16 Q24 12 8 16 Z", fill: "#111827" }),
        h("path", { d: "M13 14 Q24 0 35 14 Z", fill: "#111827" }),
        h("circle", { cx: "24", cy: "10", r: "1.8", fill: "#F8FAFC", stroke: "none" }),
      );
    case "coroa":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M15 14 L14 5 L19 9 L24 3 L29 9 L34 5 L33 14 Z", fill: "#FBBF24" }),
        h("circle", { cx: "24", cy: "10", r: "1.3", fill: "#DC2626", stroke: "none" }),
      );
    case "tiara":
      return h(
        "g",
        null,
        h("path", { d: "M15 14 Q24 9 33 14", fill: "none", stroke: "#FBBF24", strokeWidth: "1.4" }),
        h("path", {
          d: "M24 8 l1 2.2 2.3 .3 -1.7 1.5 .5 2.3 -2.1 -1.2 -2.1 1.2 .5 -2.3 -1.7 -1.5 2.3 -.3 z",
          fill: "#FDE047",
        }),
      );
    case "capacete":
      return h(
        "g",
        null,
        h("circle", {
          cx: "24",
          cy: "25",
          r: "16.5",
          fill: "#BAE6FD",
          fillOpacity: ".25",
          stroke: "#E5E7EB",
          strokeWidth: "1.6",
        }),
        h("path", {
          d: "M14 14 Q18 10 22 10",
          stroke: BRANCO,
          strokeWidth: "1.4",
          fill: "none",
          strokeLinecap: "round",
          opacity: ".8",
        }),
      );
    case "bandana":
      return h(
        "g",
        null,
        h("rect", { x: "10.5", y: "15", width: "27", height: "4", rx: "1", fill: c2 }),
        h("rect", { x: "20", y: "15.4", width: "8", height: "3.2", rx: ".6", fill: "#CBD5E1" }),
        h("path", { d: "M37 17 l6 -2 -1 4 z M37 18 l5 3 -3 1 z", fill: c2 }),
      );
    case "cartola":
      return h(
        "g",
        { ...LINHA },
        h("rect", { x: "15", y: "1", width: "18", height: "13", fill: "#111827" }),
        h("ellipse", { cx: "24", cy: "14", rx: "14", ry: "2.4", fill: "#111827" }),
        h("rect", { x: "15", y: "10", width: "18", height: "2", fill: c2, stroke: "none" }),
      );
    case "bone":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M11 18 Q11 8 24 8 Q37 8 37 18 Z", fill: c2 }),
        h("path", { d: "M24 17 H44 Q44 20 38 20 H24 Z", fill: c2 }),
      );
    case "aureola":
      return h("ellipse", {
        cx: "24",
        cy: "6",
        rx: "8",
        ry: "2.2",
        fill: "none",
        stroke: "#FDE047",
        strokeWidth: "1.8",
      });
    case "viking":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M11 19 Q11 8 24 8 Q37 8 37 19 Z", fill: "#9CA3AF" }),
        h("path", { d: "M11 16 Q4 12 6 4 Q9 11 13 12 Z", fill: "#F5F0E6" }),
        h("path", { d: "M37 16 Q44 12 42 4 Q39 11 35 12 Z", fill: "#F5F0E6" }),
        h("rect", { x: "11", y: "16", width: "26", height: "3", fill: "#6B7280", stroke: "none" }),
      );
    case "chef":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M15 15 V9 Q11 4 16 2 Q19 -2 24 1 Q29 -2 32 2 Q37 4 33 9 V15 Z", fill: "#F8FAFC" }),
      );
    case "fones":
      return h(
        "g",
        null,
        h("path", { d: "M10 24 Q10 9 24 9 Q38 9 38 24", fill: "none", stroke: "#374151", strokeWidth: "2" }),
        h("rect", {
          x: "7",
          y: "21",
          width: "5",
          height: "8",
          rx: "2",
          fill: cabelo,
          stroke: "#374151",
          strokeWidth: ".8",
        }),
        h("rect", {
          x: "36",
          y: "21",
          width: "5",
          height: "8",
          rx: "2",
          fill: cabelo,
          stroke: "#374151",
          strokeWidth: ".8",
        }),
      );
    case "samurai":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M9 19 Q9 7 24 7 Q39 7 39 19 Z", fill: "#7F1D1D" }),
        h("path", { d: "M18 9 L13 1 L22 7 M30 9 L35 1 L26 7", stroke: "#FBBF24", strokeWidth: "1.6", fill: "none" }),
      );
    case "detetive":
      return h(
        "g",
        { ...LINHA },
        h("path", { d: "M9 17 Q24 11 39 17 Q24 15 9 17 Z", fill: "#78350F" }),
        h("path", { d: "M13 15 Q14 5 24 5 Q34 5 35 15 Z", fill: "#92400E" }),
        h("rect", { x: "13.5", y: "12", width: "21", height: "2", fill: "#451A03", stroke: "none" }),
      );
    default:
      return null;
  }
};
const Acessorios = ({ d, c2 }) =>
  h(
    Frag,
    null,
    d.has("gravata") && h("path", { d: "M24 37 l-2 2 2 7 2 -7 z", fill: d.has("microfone") ? "#14B8A6" : "#DC2626" }),
    d.has("gola") &&
      h("path", {
        d: "M13 40 L18 35 L24 40 L30 35 L35 40",
        fill: "none",
        stroke: "#B91C1C",
        strokeWidth: "2",
        strokeLinejoin: "round",
      }),
    d.has("cachecol") &&
      h(
        "g",
        { fill: "#DC2626" },
        h("rect", { x: "13", y: "36", width: "22", height: "4", rx: "2" }),
        h("rect", { x: "29", y: "38", width: "4", height: "8", rx: "1.5" }),
      ),
    d.has("calculadora") &&
      h(
        "g",
        null,
        h("rect", { x: "35", y: "33", width: "9", height: "12", rx: "1.4", fill: "#374151" }),
        h("rect", { x: "36.5", y: "34.5", width: "6", height: "3", fill: "#A7F3D0" }),
        h(
          "g",
          { fill: "#E5E7EB" },
          h("rect", { x: "36.5", y: "39", width: "1.6", height: "1.6" }),
          h("rect", { x: "39.2", y: "39", width: "1.6", height: "1.6" }),
          h("rect", { x: "36.5", y: "41.6", width: "1.6", height: "1.6" }),
          h("rect", { x: "39.2", y: "41.6", width: "1.6", height: "1.6" }),
        ),
      ),
    d.has("xicara") &&
      h(
        "g",
        null,
        h("path", { d: "M10 13 H38", stroke: c2, strokeWidth: "3", strokeLinecap: "round" }),
        h("path", { d: "M38 22 Q46 22 44 30 Q42 34 38 32", fill: "none", stroke: "#E5E7EB", strokeWidth: "2.4" }),
        h("path", { d: "M20 9 q-2 -3 0 -6 M26 9 q-2 -3 0 -6", stroke: "#9CA3AF", strokeWidth: "1", fill: "none" }),
      ),
    d.has("espada") &&
      h(
        "g",
        null,
        h("rect", {
          x: "40",
          y: "18",
          width: "2",
          height: "22",
          rx: "1",
          fill: "#E5E7EB",
          stroke: "#6B7280",
          strokeWidth: ".5",
        }),
        h("rect", { x: "37.5", y: "38", width: "7", height: "2", fill: "#92400E" }),
      ),
    d.has("arco") && h("path", { d: "M42 16 Q48 30 42 44", fill: "none", stroke: "#92400E", strokeWidth: "1.6" }),
    d.has("microfone") &&
      h(
        "g",
        null,
        h("rect", { x: "38", y: "34", width: "2", height: "9", rx: "1", fill: "#374151" }),
        h("circle", { cx: "39", cy: "33", r: "2.6", fill: "#6B7280" }),
      ),
    d.has("chifre-unicornio") &&
      h("path", {
        d: "M24 13 L22 3 L26 3 Z",
        fill: "#FDE047",
        stroke: "#CA8A04",
        strokeWidth: ".5",
        transform: "rotate(0 24 8)",
      }),
    d.has("estrela") &&
      h("path", { d: "M41 6 l1.2 2.6 2.8 .4 -2 2 .5 2.8 -2.5 -1.3 -2.5 1.3 .5 -2.8 -2 -2 2.8 -.4 z", fill: "#FDE047" }),
    d.has("brilho") &&
      h(
        "g",
        { fill: BRANCO, className: "avg__brilho" },
        h("path", { d: "M8 10 l.8 2 2 .8 -2 .8 -.8 2 -.8 -2 -2 -.8 2 -.8 z" }),
        h("path", { d: "M40 36 l.6 1.4 1.4 .6 -1.4 .6 -.6 1.4 -.6 -1.4 -1.4 -.6 1.4 -.6 z" }),
      ),
    d.has("tentaculos") &&
      h(
        "g",
        { fill: "none", stroke: c2, strokeWidth: "3", strokeLinecap: "round" },
        h("path", { d: "M14 38 q-2 6 2 8" }),
        h("path", { d: "M20 40 q-1 5 1 7" }),
        h("path", { d: "M28 40 q1 5 -1 7" }),
        h("path", { d: "M34 38 q2 6 -2 8" }),
      ),
  );
const Asas = ({ cor }) =>
  h(
    "g",
    { fill: cor, fillOpacity: ".45", stroke: cor, strokeWidth: ".8" },
    h("ellipse", { className: "avg__asa-e", cx: "9", cy: "20", rx: "7", ry: "4.5", transform: "rotate(-25 16 24)" }),
    h("ellipse", { className: "avg__asa-d", cx: "39", cy: "20", rx: "7", ry: "4.5", transform: "rotate(25 32 24)" }),
  );
const AsasDeFada = ({ cor }) =>
  h(
    "g",
    { fill: cor, fillOpacity: ".4", stroke: cor, strokeWidth: ".8" },
    h("path", { className: "avg__asa-e", d: "M16 28 Q0 10 4 32 Q8 40 16 32 Z" }),
    h("path", { className: "avg__asa-d", d: "M32 28 Q48 10 44 32 Q40 40 32 32 Z" }),
  );
const AsasDeMorcego = ({ cor }) =>
  h(
    "g",
    { fill: cor, stroke: ESCURO, strokeOpacity: ".35", strokeWidth: ".7" },
    h("path", { className: "avg__asa-e", d: "M12 28 L1 18 L3 26 L0 30 L5 31 L4 36 Z" }),
    h("path", { className: "avg__asa-d", d: "M36 28 L47 18 L45 26 L48 30 L43 31 L44 36 Z" }),
  );

const GRUPOS_DA_GALERIA = [...new Set(GALERIA.map((a) => a.grupo))];
const APARENCIA_PADRAO = "inseto";

function aparenciaPorId(id) {
  return GALERIA.find((a) => a.id === id);
}

// Sorteio estável: o mesmo agente fica sempre com o mesmo bichinho no modo "misturado".
function aparenciaSorteada(chave) {
  let n = 0;
  for (let i = 0; i < chave.length; i++) n = (n * 31 + chave.charCodeAt(i)) | 0;
  return GALERIA[Math.abs(n) % GALERIA.length].id;
}

// Situação da tarefa -> reação do bichinho.
const ESTADO_DA_TAREFA = {
  na_fila: "esperando", rodando: "trabalhando", esperando_voce: "aviso", esperando_permissao: "aviso",
  feita: "concluido", falhou: "erro", parada: "dormindo", interrompida: "dormindo",
};

// O desenho de um agente. O inseto de máscara usa o mascote (inseto.js) na cor do agente; os outros vêm da galeria.
function avatar(id, situacao = "parado", tamanho = 36, indice = 7, animado = true) {
  const estado = ESTADO_DA_TAREFA[situacao] || situacao;
  const a = aparenciaPorId(id) || aparenciaPorId(APARENCIA_PADRAO);
  if (a.id === APARENCIA_PADRAO) {
    return `<span class="chibi-caixa chibi--${estado}${animado ? " chibi--vivo" : ""}">${inseto(indice, situacao, tamanho)}</span>`;
  }
  return Desenho({ a, tamanho, estado, animado, className: "" }).texto;
}

// Olhos e cabeça seguem o mouse: um único ouvinte para todos os bichinhos da tela, sem redesenhar nada.
(() => {
  if (!window.matchMedia || window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  let mouse = null;
  let pendente = false;
  const atualizar = () => {
    pendente = false;
    for (const el of document.querySelectorAll(".chibi--vivo")) {
      const r = el.getBoundingClientRect();
      if (r.width === 0 || r.bottom < 0 || r.top > innerHeight) continue;
      const dx = mouse.x - (r.left + r.width / 2);
      const dy = mouse.y - (r.top + r.height * 0.4);
      const dist = Math.hypot(dx, dy) || 1;
      const forca = Math.min(1, dist / 240);
      const nx = (dx / dist) * forca;
      const ny = (dy / dist) * forca;
      el.style.setProperty("--olhar-x", `${(nx * 1.3).toFixed(2)}px`);
      el.style.setProperty("--olhar-y", `${ny.toFixed(2)}px`);
      el.style.setProperty("--inclina", `${(nx * 7).toFixed(1)}deg`);
    }
  };
  addEventListener("pointermove", (e) => {
    mouse = { x: e.clientX, y: e.clientY };
    if (!pendente) {
      pendente = true;
      requestAnimationFrame(atualizar);
    }
  }, { passive: true });
})();
