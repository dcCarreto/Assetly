-- Dados de cada pessoa da família (as pessoas continuam sendo bens do tipo Pessoa): CPF, nascimento, parentesco e se é
-- dependente no Imposto de Renda.
CREATE TABLE IF NOT EXISTS pessoas (
    bem_id TEXT PRIMARY KEY REFERENCES bens(id) ON DELETE CASCADE,
    cpf TEXT NOT NULL DEFAULT '',
    nascimento TEXT,
    parentesco TEXT NOT NULL DEFAULT '',
    dependente_ir INTEGER NOT NULL DEFAULT 0
);

-- Consultas e exames marcados, vacinas e receitas com validade, por pessoa (aparecem na Agenda).
CREATE TABLE IF NOT EXISTS compromissos_saude (
    id TEXT PRIMARY KEY,
    bem_id TEXT NOT NULL REFERENCES bens(id) ON DELETE CASCADE,
    tipo TEXT NOT NULL,
    descricao TEXT NOT NULL,
    data TEXT NOT NULL,
    valido_ate TEXT,
    local TEXT NOT NULL DEFAULT '',
    concluido INTEGER NOT NULL DEFAULT 0
);

-- Histórico de alterações (quando e em qual computador cada registro foi criado, alterado ou excluído), gravado por gatilhos.
CREATE TABLE IF NOT EXISTS historico (
    seq INTEGER PRIMARY KEY AUTOINCREMENT,
    tabela TEXT NOT NULL,
    registro_id TEXT NOT NULL,
    bem_id TEXT,
    acao TEXT NOT NULL,
    em TEXT NOT NULL,
    dispositivo TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_historico_registro ON historico(registro_id);
CREATE INDEX IF NOT EXISTS idx_historico_bem ON historico(bem_id);

-- Nome deste computador, lido pelos gatilhos do histórico (regravado a cada abertura).
CREATE TABLE IF NOT EXISTS dispositivo_atual (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    nome TEXT NOT NULL
);
