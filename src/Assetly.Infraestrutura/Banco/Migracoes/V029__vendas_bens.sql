-- Venda de um bem: data e valor (ganho de capital no IR e saída da ficha "Bens e Direitos" no ano da venda).
CREATE TABLE IF NOT EXISTS vendas_bens (
    bem_id TEXT PRIMARY KEY REFERENCES bens(id) ON DELETE CASCADE,
    vendido_em TEXT NOT NULL,
    valor TEXT NOT NULL,
    moeda TEXT NOT NULL
);
