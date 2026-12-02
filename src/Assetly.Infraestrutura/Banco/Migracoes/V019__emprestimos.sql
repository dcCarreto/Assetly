-- Empréstimos e financiamentos (as parcelas são lançamentos com origem no empréstimo).
CREATE TABLE IF NOT EXISTS emprestimos (
    id TEXT PRIMARY KEY,
    descricao TEXT NOT NULL,
    tipo TEXT NOT NULL,
    credor TEXT NOT NULL DEFAULT '',
    sistema TEXT NOT NULL,
    valor_financiado TEXT NOT NULL,
    taxa_mensal TEXT NOT NULL,
    parcelas INTEGER NOT NULL,
    primeiro_vencimento TEXT NOT NULL,
    conta_id TEXT NOT NULL REFERENCES contas_financeiras(id),
    titular_id TEXT REFERENCES bens(id) ON DELETE SET NULL,
    bem_id TEXT REFERENCES bens(id) ON DELETE SET NULL
);
