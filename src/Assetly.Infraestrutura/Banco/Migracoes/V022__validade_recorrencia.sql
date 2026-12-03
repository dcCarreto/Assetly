-- Validade dos documentos (CNH, passaporte, apólice...) e manutenções que se repetem a cada tantos meses.
ALTER TABLE documentos ADD COLUMN valido_ate TEXT;
ALTER TABLE manutencoes ADD COLUMN repetir_meses INTEGER;

-- Com quantos dias de antecedência cada vencimento vira aviso (escolha do usuário).
CREATE TABLE IF NOT EXISTS antecedencias (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    json TEXT NOT NULL
);
