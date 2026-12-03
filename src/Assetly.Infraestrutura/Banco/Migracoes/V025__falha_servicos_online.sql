-- Última falha de cada serviço online: mostrada em Configurações e usada para não tentar de novo a cada ciclo sem internet.
ALTER TABLE servicos_online ADD COLUMN falhou_em TEXT;
ALTER TABLE servicos_online ADD COLUMN ultima_falha TEXT;
