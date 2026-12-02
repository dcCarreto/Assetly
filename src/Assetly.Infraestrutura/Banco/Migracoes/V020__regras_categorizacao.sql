-- Regras de categorização da importação de extratos ("descrição contém UBER → Transporte").
CREATE TABLE IF NOT EXISTS regras_categorizacao (
    id TEXT PRIMARY KEY,
    contem TEXT NOT NULL,
    categoria_id TEXT NOT NULL REFERENCES categorias_financeiras(id) ON DELETE CASCADE,
    titular_id TEXT REFERENCES bens(id) ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS idx_lancamentos_id_externo ON lancamentos(conta_id, id_externo);
