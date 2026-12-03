-- Exclusões que podem ser desfeitas por 30 dias: cada exclusão feita pelo usuário é um lote; gatilhos (recriados a cada
-- abertura, para acompanhar as colunas) guardam as linhas apagadas ou alteradas enquanto o lote está ativo.
CREATE TABLE IF NOT EXISTS exclusoes (
    lote TEXT PRIMARY KEY,
    descricao TEXT NOT NULL,
    em TEXT NOT NULL,
    arquivos TEXT NOT NULL DEFAULT '',
    ativo INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS exclusoes_registros (
    seq INTEGER PRIMARY KEY AUTOINCREMENT,
    lote TEXT NOT NULL REFERENCES exclusoes(lote) ON DELETE CASCADE,
    tabela TEXT NOT NULL,
    acao TEXT NOT NULL,
    linha TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_exclusoes_registros_lote ON exclusoes_registros(lote);
