-- Financeiro: contas e cartões, categorias, lançamentos e a conta/categoria escolhida para os registros de outros módulos
-- (contas de bens, manutenções, abastecimentos, gastos de saúde), que entram no livro-caixa sem ser digitados de novo.
CREATE TABLE IF NOT EXISTS contas_financeiras (
    id TEXT PRIMARY KEY,
    nome TEXT NOT NULL,
    tipo TEXT NOT NULL,
    instituicao TEXT NOT NULL DEFAULT '',
    moeda TEXT NOT NULL,
    saldo_inicial TEXT NOT NULL,
    saldo_inicial_em TEXT NOT NULL,
    titular_id TEXT REFERENCES bens(id) ON DELETE SET NULL,
    arquivada INTEGER NOT NULL DEFAULT 0,
    limite TEXT,
    dia_fechamento INTEGER,
    dia_vencimento INTEGER,
    conta_pagamento_id TEXT
);

CREATE TABLE IF NOT EXISTS categorias_financeiras (
    id TEXT PRIMARY KEY,
    nome TEXT NOT NULL,
    tipo TEXT NOT NULL,
    pai_id TEXT,
    sistema INTEGER NOT NULL DEFAULT 0,
    oculta INTEGER NOT NULL DEFAULT 0
);

-- Sem ON DELETE CASCADE na conta: excluir uma conta com lançamentos é recusado (arquiva-se a conta).
CREATE TABLE IF NOT EXISTS lancamentos (
    id TEXT PRIMARY KEY,
    tipo TEXT NOT NULL,
    conta_id TEXT NOT NULL REFERENCES contas_financeiras(id),
    conta_destino_id TEXT REFERENCES contas_financeiras(id),
    valor TEXT NOT NULL,
    moeda TEXT NOT NULL,
    data TEXT NOT NULL,
    pago_em TEXT,
    descricao TEXT NOT NULL,
    categoria_id TEXT,
    titular_id TEXT REFERENCES bens(id) ON DELETE SET NULL,
    bem_id TEXT REFERENCES bens(id) ON DELETE SET NULL,
    observacoes TEXT NOT NULL DEFAULT '',
    parcela INTEGER,
    total_parcelas INTEGER,
    grupo_id TEXT,
    recorrente INTEGER NOT NULL DEFAULT 0,
    id_externo TEXT NOT NULL DEFAULT '',
    fatura_referencia TEXT,
    origem_tipo TEXT,
    origem_id TEXT
);

CREATE INDEX IF NOT EXISTS idx_lancamentos_conta ON lancamentos(conta_id);
CREATE INDEX IF NOT EXISTS idx_lancamentos_data ON lancamentos(data);
CREATE INDEX IF NOT EXISTS idx_lancamentos_origem ON lancamentos(origem_id);

CREATE TABLE IF NOT EXISTS vinculos_financeiros (
    origem_tipo TEXT NOT NULL,
    origem_id TEXT NOT NULL,
    conta_id TEXT REFERENCES contas_financeiras(id) ON DELETE SET NULL,
    categoria_id TEXT,
    titular_id TEXT REFERENCES bens(id) ON DELETE SET NULL,
    PRIMARY KEY (origem_tipo, origem_id)
);

CREATE TABLE IF NOT EXISTS configuracao_financeira (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    conta_padrao_id TEXT REFERENCES contas_financeiras(id) ON DELETE SET NULL
);
