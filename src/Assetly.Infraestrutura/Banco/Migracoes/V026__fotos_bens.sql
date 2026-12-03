-- Foto principal de cada bem: uma imagem já anexada como documento (miniatura na tabela, inventário e ficha impressos).
CREATE TABLE IF NOT EXISTS fotos_bens (
    bem_id TEXT PRIMARY KEY REFERENCES bens(id) ON DELETE CASCADE,
    documento_id TEXT NOT NULL REFERENCES documentos(id) ON DELETE CASCADE
);
