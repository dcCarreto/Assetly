-- Reembolso do plano nos gastos de saúde (o IR só aceita o que não foi devolvido).
ALTER TABLE gastos_saude ADD COLUMN reembolso_pedido_em TEXT;
ALTER TABLE gastos_saude ADD COLUMN valor_reembolsado TEXT;

-- Convênio completo: mensalidade (vira gasto de saúde dedutível), beneficiários, carências e CNPJ da operadora.
ALTER TABLE saude ADD COLUMN mensalidade_valor TEXT;
ALTER TABLE saude ADD COLUMN mensalidade_moeda TEXT;
ALTER TABLE saude ADD COLUMN dia_vencimento INTEGER NOT NULL DEFAULT 10;
ALTER TABLE saude ADD COLUMN mensalidades_desde TEXT;
ALTER TABLE saude ADD COLUMN mensalidades_lancadas_ate TEXT;
ALTER TABLE saude ADD COLUMN beneficiarios TEXT NOT NULL DEFAULT '';
ALTER TABLE saude ADD COLUMN carencias TEXT NOT NULL DEFAULT '';
ALTER TABLE saude ADD COLUMN cnpj_operadora TEXT NOT NULL DEFAULT '';
