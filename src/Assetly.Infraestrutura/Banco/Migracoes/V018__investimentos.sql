-- Investimentos (ações, FIIs, renda fixa, Tesouro, fundos, cripto, previdência), operações, índices do Banco Central guardados
-- para calcular a renda fixa sem internet, e a escolha do usuário sobre cotações online.
CREATE TABLE IF NOT EXISTS ativos (
    id TEXT PRIMARY KEY,
    nome TEXT NOT NULL,
    codigo TEXT NOT NULL DEFAULT '',
    classe TEXT NOT NULL,
    moeda TEXT NOT NULL,
    conta_id TEXT REFERENCES contas_financeiras(id) ON DELETE SET NULL,
    titular_id TEXT REFERENCES bens(id) ON DELETE SET NULL,
    indexador TEXT,
    taxa TEXT,
    vencimento TEXT,
    isento_ir INTEGER NOT NULL DEFAULT 0,
    cnpj TEXT NOT NULL DEFAULT '',
    cotacao TEXT,
    cotacao_em TEXT,
    fonte_cotacao TEXT NOT NULL DEFAULT '',
    arquivado INTEGER NOT NULL DEFAULT 0
);

-- Sem cascata: excluir um investimento com operações é recusado (o histórico é usado no imposto de renda).
CREATE TABLE IF NOT EXISTS operacoes_investimento (
    id TEXT PRIMARY KEY,
    ativo_id TEXT NOT NULL REFERENCES ativos(id),
    tipo TEXT NOT NULL,
    data TEXT NOT NULL,
    quantidade TEXT NOT NULL,
    valor TEXT NOT NULL,
    custos TEXT NOT NULL DEFAULT '0',
    imposto_retido TEXT NOT NULL DEFAULT '0',
    day_trade INTEGER NOT NULL DEFAULT 0,
    observacao TEXT NOT NULL DEFAULT ''
);

CREATE INDEX IF NOT EXISTS idx_operacoes_investimento_ativo ON operacoes_investimento(ativo_id);

CREATE TABLE IF NOT EXISTS indices_economicos (
    serie INTEGER NOT NULL,
    data TEXT NOT NULL,
    valor TEXT NOT NULL,
    PRIMARY KEY (serie, data)
);

ALTER TABLE configuracao_financeira ADD COLUMN cotacoes_automaticas INTEGER NOT NULL DEFAULT 0;
ALTER TABLE configuracao_financeira ADD COLUMN aviso_cotacoes_aceito INTEGER NOT NULL DEFAULT 0;
ALTER TABLE configuracao_financeira ADD COLUMN cotacoes_atualizadas_em TEXT;
