-- Orçamento mensal por categoria (e pessoa) e metas de dinheiro guardado.
CREATE TABLE IF NOT EXISTS orcamentos (
    id TEXT PRIMARY KEY,
    categoria_id TEXT NOT NULL REFERENCES categorias_financeiras(id) ON DELETE CASCADE,
    titular_id TEXT REFERENCES bens(id) ON DELETE CASCADE,
    limite_mensal TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS metas (
    id TEXT PRIMARY KEY,
    nome TEXT NOT NULL,
    valor_alvo TEXT NOT NULL,
    prazo TEXT,
    conta_id TEXT REFERENCES contas_financeiras(id) ON DELETE SET NULL,
    guardado TEXT NOT NULL DEFAULT '0'
);
