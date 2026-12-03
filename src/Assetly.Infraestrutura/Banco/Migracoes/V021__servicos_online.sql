-- Serviços online (CEP, CNPJ, FIPE, câmbio, feriados): escolha do usuário neste computador e o que foi obtido.
CREATE TABLE IF NOT EXISTS servicos_online (
    servico TEXT PRIMARY KEY,
    automatico INTEGER NOT NULL DEFAULT 0,
    aviso_aceito INTEGER NOT NULL DEFAULT 0,
    atualizado_em TEXT
);

CREATE TABLE IF NOT EXISTS cambio (
    moeda TEXT PRIMARY KEY,
    valor TEXT NOT NULL,
    data TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS feriados (
    data TEXT PRIMARY KEY,
    nome TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS fipe_veiculos (
    bem_id TEXT PRIMARY KEY REFERENCES bens(id) ON DELETE CASCADE,
    tipo TEXT NOT NULL,
    codigo_fipe TEXT NOT NULL,
    ano TEXT NOT NULL,
    descricao TEXT NOT NULL DEFAULT '',
    valor TEXT,
    mes_referencia TEXT NOT NULL DEFAULT '',
    consultado_em TEXT
);
