-- Contrato de locação de um imóvel: início (aniversário do reajuste), índice, último reajuste aplicado e se o inquilino é
-- pessoa jurídica (aí o imposto é retido na fonte e o aluguel não entra no carnê-leão).
CREATE TABLE IF NOT EXISTS contratos_aluguel (
    bem_id TEXT PRIMARY KEY REFERENCES bens(id) ON DELETE CASCADE,
    inicio TEXT NOT NULL,
    indice TEXT NOT NULL,
    ultimo_reajuste TEXT,
    inquilino_pj INTEGER NOT NULL DEFAULT 0
);
