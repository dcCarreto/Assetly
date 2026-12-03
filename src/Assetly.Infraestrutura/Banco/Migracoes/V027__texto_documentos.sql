-- Texto de dentro de cada documento (OCR de imagens e PDFs, texto de arquivos simples), para a busca geral achar
-- "geladeira" dentro da nota. Derivado dos arquivos: refeito quando o arquivo muda (assinatura).
CREATE TABLE IF NOT EXISTS documentos_texto (
    documento_id TEXT PRIMARY KEY REFERENCES documentos(id) ON DELETE CASCADE,
    assinatura TEXT NOT NULL,
    texto TEXT NOT NULL
);
