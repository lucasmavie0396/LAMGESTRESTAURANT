/* =====================================================================================================
   LAMGest Restaurant — queries SQL Server para situações críticas
   -----------------------------------------------------------------------------------------------------
   Para usar SÓ quando a aplicação não resolve a situação. Abrir no SQL Server Management Studio
   (ligado a .\SYSON, ou à instância do cliente), seleccionar UM bloco e executar só esse bloco (F5).
   Pela linha de comandos: sqlcmd -S .\SYSON -E -f 65001 -i SQL-Situacoes-Criticas.sql (o ficheiro é UTF-8).

   Regras:
   - Fazer sempre a cópia de segurança do bloco 0 antes de qualquer alteração.
   - Os blocos que alteram dados correm numa transacção e, com @Confirmar = 0, mostram o que fariam e
     DESFAZEM tudo (ROLLBACK). Só depois de ver o resultado, mudar para @Confirmar = 1 e voltar a executar.
   - Cada alteração fica na auditoria (RegistosAuditoria, acção «sql.…», utilizador «SQL: <conta Windows>»).
   - Nunca se apagam pedidos, pagamentos, documentos, movimentos de stock nem a auditoria.
   - A instância pode ter outras bases (ex.: MZullo_Rest): confirmar que o USE aponta para a base certa.
   ===================================================================================================== */

USE LAMGestRestaurantDB;   -- confirmar o nome da base antes de executar
GO
SET QUOTED_IDENTIFIER ON;  -- obrigatório (índices filtrados); o SSMS já usa, o sqlcmd não
SET ANSI_NULLS ON;
GO

/* =====================================================================================================
   0. CÓPIA DE SEGURANÇA ANTES DE QUALQUER ALTERAÇÃO
   Grava na pasta de backups da instância (ver o caminho na mensagem). COPY_ONLY: não mexe na sequência
   das cópias automáticas.
   ===================================================================================================== */
DECLARE @pasta nvarchar(400) = CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(400));
DECLARE @ficheiro nvarchar(600) = @pasta + N'\' + DB_NAME() + N'_antes-sql_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss') + N'.bak';
DECLARE @base sysname = DB_NAME();
BACKUP DATABASE @base TO DISK = @ficheiro WITH COPY_ONLY, INIT, CHECKSUM;
RESTORE VERIFYONLY FROM DISK = @ficheiro WITH CHECKSUM;
PRINT N'Cópia gravada e verificada: ' + @ficheiro;
GO

/* =====================================================================================================
   1. DIAGNÓSTICO RÁPIDO (só leitura — pode executar-se à vontade)
   ===================================================================================================== */
-- 1.1 Dias de operação recentes e o que está aberto
SELECT TOP 10 Id, Data, Estado, Numero, AbertoEmUtc, FechadoEmUtc, MotivoAnulacao
FROM DiasOperacao ORDER BY Data DESC, Id DESC;

-- 1.2 Caixas abertos (sessões) e de que dia
SELECT s.Id, s.DiaOperacaoId, t.Nome AS Terminal, u.UserName AS AbertoPor, s.AbertaEmUtc, s.FundoInicial
FROM SessoesCaixa s
JOIN Terminais t ON t.Id = s.TerminalId
LEFT JOIN Utilizadores u ON u.Id = s.UtilizadorAberturaId
WHERE s.Estado = 'Aberta';

-- 1.3 Pedidos (contas) ainda abertos
SELECT p.Id, p.Numero, p.Tipo, m.Nome AS Mesa, p.Total, p.TotalPago, p.CriadoEmUtc
FROM Pedidos p LEFT JOIN Mesas m ON m.Id = p.MesaId
WHERE p.Estado = 'Aberto' ORDER BY p.CriadoEmUtc;

-- 1.4 Mesas marcadas como ocupadas SEM nenhum pedido aberto (mesa «presa»; ver bloco 4)
SELECT m.Id, m.Nome, m.Estado, m.OcupadaDesdeUtc
FROM Mesas m
WHERE m.Estado = 'Ocupada'
  AND NOT EXISTS (SELECT 1 FROM Pedidos p WHERE p.MesaId = m.Id AND p.Estado = 'Aberto');

-- 1.5 Trabalhos de impressão dos postos por concluir
SELECT Id, TerminalId, NomeWindows, Titulo, CriadoEmUtc, EntregueEmUtc
FROM TrabalhosImpressaoPosto WHERE ConcluidoEmUtc IS NULL ORDER BY CriadoEmUtc;

-- 1.6 Utilizadores bloqueados por tentativas falhadas
SELECT Id, UserName, Activo, AccessFailedCount, LockoutEnd
FROM Utilizadores WHERE LockoutEnd > SYSDATETIMEOFFSET() OR AccessFailedCount > 0;

-- 1.7 Tamanho da base e do registo de transacções (log) e porque é que o log não encolhe
SELECT name, type_desc, size * 8 / 1024 AS TamanhoMB, physical_name FROM sys.database_files;
SELECT name, recovery_model_desc, log_reuse_wait_desc, state_desc, user_access_desc
FROM sys.databases WHERE name = DB_NAME();

-- 1.8 Pedidos bloqueados por outra ligação (o sistema «pendurado»)
SELECT r.session_id, r.blocking_session_id, r.wait_type, r.wait_time / 1000 AS EsperaSeg,
       s.host_name, s.program_name, t.text AS Comando
FROM sys.dm_exec_requests r
JOIN sys.dm_exec_sessions s ON s.session_id = r.session_id
CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
WHERE r.blocking_session_id <> 0 OR r.session_id IN (SELECT blocking_session_id FROM sys.dm_exec_requests);
GO

/* =====================================================================================================
   2. REABRIR O ÚLTIMO DIA FECHADO
   Quando: fechou-se o dia por engano ou faltou lançar algo. Atenção:
   - Só o ÚLTIMO dia fechado, e só se não houver outro dia aberto.
   - O número do fecho (série FD) é libertado: ao fechar de novo, o dia recebe o número seguinte
     da série (o antigo fica registado na auditoria). O resumo gravado no fecho é recalculado.
   - Os caixas desse dia continuam fechados; para reabrir um caixa ver o bloco 3.
   ===================================================================================================== */
SET XACT_ABORT ON;
DECLARE @Confirmar bit = 0;                       -- 0 = só simular; 1 = gravar
DECLARE @Motivo nvarchar(400) = N'Escrever aqui o motivo (ex.: faltou lançar a despesa X)';

DECLARE @DiaId int, @Data date, @Numero nvarchar(30), @FechadoEm datetime2;
SELECT TOP 1 @DiaId = Id, @Data = Data, @Numero = Numero, @FechadoEm = FechadoEmUtc
FROM DiasOperacao WHERE Estado <> 'Anulado' ORDER BY Data DESC, Id DESC;

BEGIN TRY
    IF EXISTS (SELECT 1 FROM DiasOperacao WHERE Estado = 'Aberto')
        THROW 50001, N'Já existe um dia aberto: feche-o ou anule-o na aplicação antes de reabrir outro.', 1;
    IF @DiaId IS NULL OR NOT EXISTS (SELECT 1 FROM DiasOperacao WHERE Id = @DiaId AND Estado = 'Fechado')
        THROW 50002, N'O último dia não está fechado: não há nada a reabrir.', 1;

    BEGIN TRANSACTION;
    UPDATE DiasOperacao
    SET Estado = 'Aberto', FechadoEmUtc = NULL, UtilizadorFechoId = NULL, ObservacoesFecho = NULL,
        Numero = NULL, Resumo = NULL, AlteradoEmUtc = SYSUTCDATETIME(), AlteradoPorId = NULL
    WHERE Id = @DiaId AND Estado = 'Fechado';

    INSERT RegistosAuditoria (DataUtc, UtilizadorId, NomeUtilizador, Accao, Entidade, EntidadeId, Detalhes)
    VALUES (SYSUTCDATETIME(), NULL, N'SQL: ' + SUSER_SNAME(), 'sql.dia.reabrir', 'DiaOperacao', CAST(@DiaId AS nvarchar(60)),
            (SELECT @Data AS Data, @Numero AS NumeroAnterior, @FechadoEm AS FechadoEmUtc, @Motivo AS Motivo FOR JSON PATH, WITHOUT_ARRAY_WRAPPER));

    SELECT Id, Data, Estado, Numero, FechadoEmUtc FROM DiasOperacao WHERE Id = @DiaId;
    IF @Confirmar = 1 BEGIN COMMIT; PRINT N'Dia reaberto.'; END
    ELSE BEGIN ROLLBACK; PRINT N'SIMULAÇÃO: nada foi gravado. Mude @Confirmar para 1 para reabrir.'; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH
GO

/* =====================================================================================================
   3. REABRIR UM CAIXA (SESSÃO) FECHADO
   Quando: o operador fechou o caixa com a contagem errada. O dia do caixa tem de estar aberto
   (se não estiver, reabrir primeiro o dia — bloco 2). A contagem antiga fica guardada na auditoria
   e é retirada, para que o novo fecho grave a contagem certa.
   ===================================================================================================== */
SET XACT_ABORT ON;
DECLARE @Confirmar bit = 0;
DECLARE @SessaoId int = 0;                        -- Id do caixa (ver Caixa → Sessões, ou o bloco 1.2)
DECLARE @Motivo nvarchar(400) = N'Escrever aqui o motivo';

BEGIN TRY
    DECLARE @Utilizador int, @Dia int;
    SELECT @Utilizador = UtilizadorAberturaId, @Dia = DiaOperacaoId FROM SessoesCaixa WHERE Id = @SessaoId AND Estado = 'Fechada';
    IF @Utilizador IS NULL
        THROW 50011, N'Caixa não encontrado ou não está fechado.', 1;
    IF @Dia IS NOT NULL AND NOT EXISTS (SELECT 1 FROM DiasOperacao WHERE Id = @Dia AND Estado = 'Aberto')
        THROW 50012, N'O dia deste caixa não está aberto: reabra primeiro o dia (bloco 2).', 1;
    IF EXISTS (SELECT 1 FROM SessoesCaixa WHERE UtilizadorAberturaId = @Utilizador AND Estado = 'Aberta')
        THROW 50013, N'Este operador já tem outro caixa aberto: feche-o primeiro.', 1;

    BEGIN TRANSACTION;
    INSERT RegistosAuditoria (DataUtc, UtilizadorId, NomeUtilizador, Accao, Entidade, EntidadeId, Detalhes)
    SELECT SYSUTCDATETIME(), NULL, N'SQL: ' + SUSER_SNAME(), 'sql.caixa.reabrir', 'SessaoCaixa', CAST(@SessaoId AS nvarchar(60)),
           (SELECT @Motivo AS Motivo, s.FechadaEmUtc, s.ObservacoesFecho,
                   (SELECT f.MetodoPagamentoId, f.ValorEsperado, f.ValorContado, f.Diferenca
                    FROM FechoCaixaLinhas f WHERE f.SessaoCaixaId = s.Id FOR JSON PATH) AS ContagemAnterior
            FROM SessoesCaixa s WHERE s.Id = @SessaoId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);

    DELETE FROM FechoCaixaLinhas WHERE SessaoCaixaId = @SessaoId;
    UPDATE SessoesCaixa
    SET Estado = 'Aberta', FechadaEmUtc = NULL, UtilizadorFechoId = NULL, ObservacoesFecho = NULL,
        AlteradoEmUtc = SYSUTCDATETIME(), AlteradoPorId = NULL
    WHERE Id = @SessaoId;

    SELECT Id, Estado, AbertaEmUtc, FechadaEmUtc FROM SessoesCaixa WHERE Id = @SessaoId;
    IF @Confirmar = 1 BEGIN COMMIT; PRINT N'Caixa reaberto.'; END
    ELSE BEGIN ROLLBACK; PRINT N'SIMULAÇÃO: nada foi gravado. Mude @Confirmar para 1 para reabrir.'; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH
GO

/* =====================================================================================================
   4. LIBERTAR MESAS «PRESAS» (ocupadas sem nenhuma conta aberta)
   Nunca liberta uma mesa que tenha um pedido aberto: essa conta tem de ser paga, transferida ou anulada
   na aplicação.
   ===================================================================================================== */
SET XACT_ABORT ON;
DECLARE @Confirmar bit = 0;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @Libertadas TABLE (Id int, Nome nvarchar(100), OcupadaDesdeUtc datetime2);
    UPDATE m SET Estado = 'Livre', OcupadaDesdeUtc = NULL, AlteradoEmUtc = SYSUTCDATETIME(), AlteradoPorId = NULL
    OUTPUT inserted.Id, inserted.Nome, deleted.OcupadaDesdeUtc INTO @Libertadas
    FROM Mesas m
    WHERE m.Estado = 'Ocupada'
      AND NOT EXISTS (SELECT 1 FROM Pedidos p WHERE p.MesaId = m.Id AND p.Estado = 'Aberto');

    IF EXISTS (SELECT 1 FROM @Libertadas)
        INSERT RegistosAuditoria (DataUtc, UtilizadorId, NomeUtilizador, Accao, Entidade, EntidadeId, Detalhes)
        SELECT SYSUTCDATETIME(), NULL, N'SQL: ' + SUSER_SNAME(), 'sql.mesa.libertar', 'Mesa', CAST(Id AS nvarchar(60)),
               (SELECT l.Nome, l.OcupadaDesdeUtc FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
        FROM @Libertadas l;

    SELECT * FROM @Libertadas;
    IF @Confirmar = 1 BEGIN COMMIT; PRINT N'Mesas libertadas.'; END
    ELSE BEGIN ROLLBACK; PRINT N'SIMULAÇÃO: nada foi gravado. Mude @Confirmar para 1 para libertar.'; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH
GO

/* =====================================================================================================
   5. ELIMINAR PRODUTOS INACTIVOS QUE NUNCA FORAM USADOS
   Só apaga produtos desactivados que NUNCA entraram num pedido nem num documento (factura, recibo…).
   Os que já foram vendidos ficam desactivados para sempre (o histórico precisa deles) e aparecem na
   lista 5.1 com o motivo. Apaga também a configuração própria do produto: preços por tabela,
   promoções que o indicam, grupos de acompanhamentos e a ficha técnica (receita).
   ===================================================================================================== */
-- 5.1 Lista dos produtos inactivos e se podem ou não ser apagados (só leitura)
SELECT p.Id, p.Codigo, p.Nome,
       (SELECT COUNT(*) FROM PedidoItens i WHERE i.ProdutoId = p.Id) AS VezesEmPedidos,
       (SELECT COUNT(*) FROM DocumentoLinhas d WHERE d.ProdutoId = p.Id) AS VezesEmDocumentos,
       CASE WHEN EXISTS (SELECT 1 FROM PedidoItens i WHERE i.ProdutoId = p.Id)
              OR EXISTS (SELECT 1 FROM DocumentoLinhas d WHERE d.ProdutoId = p.Id)
            THEN N'Não: já foi vendido (fica desactivado)' ELSE N'Sim' END AS PodeApagar
FROM Produtos p WHERE p.Activo = 0 ORDER BY PodeApagar DESC, p.Nome;
GO

-- 5.2 Apagar os que podem ser apagados
SET XACT_ABORT ON;
DECLARE @Confirmar bit = 0;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @Apagar TABLE (Id int PRIMARY KEY, Codigo nvarchar(50), Nome nvarchar(200));
    INSERT @Apagar (Id, Codigo, Nome)
    SELECT p.Id, p.Codigo, p.Nome FROM Produtos p
    WHERE p.Activo = 0
      AND NOT EXISTS (SELECT 1 FROM PedidoItens i WHERE i.ProdutoId = p.Id)
      AND NOT EXISTS (SELECT 1 FROM DocumentoLinhas d WHERE d.ProdutoId = p.Id);

    INSERT RegistosAuditoria (DataUtc, UtilizadorId, NomeUtilizador, Accao, Entidade, EntidadeId, Detalhes)
    SELECT SYSUTCDATETIME(), NULL, N'SQL: ' + SUSER_SNAME(), 'sql.produto.eliminar', 'Produto', CAST(a.Id AS nvarchar(60)),
           (SELECT a.Codigo, a.Nome FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
    FROM @Apagar a;

    DELETE ri FROM ReceitaItens ri JOIN Receitas r ON r.Id = ri.ReceitaId WHERE r.ProdutoId IN (SELECT Id FROM @Apagar);
    DELETE FROM Receitas                      WHERE ProdutoId IN (SELECT Id FROM @Apagar);
    DELETE FROM PrecosProdutos                WHERE ProdutoId IN (SELECT Id FROM @Apagar);
    DELETE FROM PromocoesAlvos                WHERE ProdutoId IN (SELECT Id FROM @Apagar);
    DELETE FROM ProdutosGruposAcompanhamentos WHERE ProdutoId IN (SELECT Id FROM @Apagar);
    DELETE FROM Produtos                      WHERE Id        IN (SELECT Id FROM @Apagar);

    SELECT COUNT(*) AS ProdutosApagados FROM @Apagar;
    SELECT * FROM @Apagar ORDER BY Nome;
    IF @Confirmar = 1 BEGIN COMMIT; PRINT N'Produtos apagados.'; END
    ELSE BEGIN ROLLBACK; PRINT N'SIMULAÇÃO: nada foi gravado. Mude @Confirmar para 1 para apagar.'; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;   -- erro 547 (FOREIGN KEY): o produto é usado noutra tabela; nada foi apagado
END CATCH
GO

/* =====================================================================================================
   6. DESBLOQUEAR UM UTILIZADOR (muitas tentativas de entrada falhadas)
   Não altera a palavra-passe: para isso usar Utilizadores → Repor palavra-passe na aplicação, ou,
   se for o único administrador, o comando «bootstrap-admin».
   ===================================================================================================== */
SET XACT_ABORT ON;
DECLARE @Confirmar bit = 0;
DECLARE @Nome nvarchar(256) = N'nome.do.utilizador';
BEGIN TRY
    BEGIN TRANSACTION;
    UPDATE Utilizadores SET LockoutEnd = NULL, AccessFailedCount = 0 WHERE UserName = @Nome;
    IF @@ROWCOUNT = 0 THROW 50021, N'Utilizador não encontrado.', 1;
    INSERT RegistosAuditoria (DataUtc, UtilizadorId, NomeUtilizador, Accao, Entidade, EntidadeId, Detalhes)
    SELECT SYSUTCDATETIME(), NULL, N'SQL: ' + SUSER_SNAME(), 'sql.utilizador.desbloquear', 'Utilizador', CAST(Id AS nvarchar(60)), NULL
    FROM Utilizadores WHERE UserName = @Nome;
    SELECT Id, UserName, Activo, LockoutEnd, AccessFailedCount FROM Utilizadores WHERE UserName = @Nome;
    IF @Confirmar = 1 BEGIN COMMIT; PRINT N'Utilizador desbloqueado.'; END
    ELSE BEGIN ROLLBACK; PRINT N'SIMULAÇÃO: nada foi gravado. Mude @Confirmar para 1 para desbloquear.'; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH
GO

/* =====================================================================================================
   7. TRABALHOS DE IMPRESSÃO PRESOS NUM POSTO
   Marca como concluídos os trabalhos com mais de 1 hora que o posto nunca acabou de imprimir, para que
   não saiam todos de repente quando a impressora voltar. Não reimprime nada.
   ===================================================================================================== */
SET XACT_ABORT ON;
DECLARE @Confirmar bit = 0;
DECLARE @MaisDeMinutos int = 60;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @Trabalhos TABLE (Id int, TerminalId int, Titulo nvarchar(200));
    UPDATE TrabalhosImpressaoPosto SET ConcluidoEmUtc = SYSUTCDATETIME()
    OUTPUT inserted.Id, inserted.TerminalId, inserted.Titulo INTO @Trabalhos
    WHERE ConcluidoEmUtc IS NULL AND CriadoEmUtc < DATEADD(MINUTE, -@MaisDeMinutos, SYSUTCDATETIME());
    IF EXISTS (SELECT 1 FROM @Trabalhos)
        INSERT RegistosAuditoria (DataUtc, UtilizadorId, NomeUtilizador, Accao, Entidade, EntidadeId, Detalhes)
        VALUES (SYSUTCDATETIME(), NULL, N'SQL: ' + SUSER_SNAME(), 'sql.impressao.descartar', 'TrabalhoImpressaoPosto', NULL,
                (SELECT COUNT(*) AS Trabalhos FROM @Trabalhos FOR JSON PATH, WITHOUT_ARRAY_WRAPPER));
    SELECT * FROM @Trabalhos;
    IF @Confirmar = 1 BEGIN COMMIT; PRINT N'Trabalhos marcados como concluídos.'; END
    ELSE BEGIN ROLLBACK; PRINT N'SIMULAÇÃO: nada foi gravado. Mude @Confirmar para 1.'; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH
GO

/* =====================================================================================================
   8. SISTEMA «PENDURADO» POR UMA LIGAÇÃO BLOQUEADA
   Ver primeiro o bloco 1.8. A sessão que bloqueia é a da coluna blocking_session_id que não está
   ela própria bloqueada. Terminar essa ligação desfaz o que ela estava a gravar (não perde dados já
   gravados). Substituir 0 pelo número e executar.
   ===================================================================================================== */
-- KILL 0;
GO

/* =====================================================================================================
   9. DISCO CHEIO / REGISTO DE TRANSACÇÕES (LOG) GRANDE
   A aplicação já faz isto em Configurações → Sistema → Limpeza e espaço; usar este bloco só se a
   aplicação não abrir. A base está em recuperação SIMPLE: o log pode ser encolhido depois de um
   CHECKPOINT. Se log_reuse_wait_desc (bloco 1.7) for ACTIVE_TRANSACTION, ver o bloco 8 primeiro.
   ===================================================================================================== */
CHECKPOINT;
DBCC SHRINKFILE (2, 256);   -- ficheiro 2 = log; fica com cerca de 256 MB
SELECT name, type_desc, size * 8 / 1024 AS TamanhoMB FROM sys.database_files;
GO

/* =====================================================================================================
   10. BASE DE DADOS CORROMPIDA
   Sinais: erros 823, 824 ou 825 no registo do SQL Server, «consistency error», a base em estado
   SUSPECT ou RECOVERY_PENDING, ou a aplicação a falhar sempre na mesma tabela.
   Ordem: 10.1 diagnosticar → 10.2 RESTAURAR a última cópia boa (a solução certa) → 10.3/10.4 reparar
   só se não houver cópia. Antes de 10.2–10.4: parar o serviço LAMGest Restaurant no servidor
   (services.msc) para que nenhum posto grave durante a operação.
   ===================================================================================================== */
-- 10.1 Diagnóstico (só leitura; pode demorar alguns minutos)
SELECT name, state_desc, user_access_desc FROM sys.databases WHERE name = N'LAMGestRestaurantDB';
SELECT * FROM msdb.dbo.suspect_pages WHERE database_id = DB_ID(N'LAMGestRestaurantDB');
DBCC CHECKDB (N'LAMGestRestaurantDB') WITH NO_INFOMSGS, ALL_ERRORMSGS;
-- No fim da mensagem, o CHECKDB diz o nível mínimo de reparação: «repair_rebuild» (sem perda de dados)
-- ou «repair_allow_data_loss» (com perda). Guardar a mensagem completa.
GO

-- 10.2 Restaurar a última cópia boa (SOLUÇÃO RECOMENDADA)
--      a) Ver as cópias disponíveis e quando foram feitas:
SELECT TOP 10 b.database_name, b.backup_finish_date, m.physical_device_name
FROM msdb.dbo.backupset b JOIN msdb.dbo.backupmediafamily m ON m.media_set_id = b.media_set_id
WHERE b.database_name = N'LAMGestRestaurantDB' ORDER BY b.backup_finish_date DESC;
--      b) Confirmar que a cópia escolhida está boa (substituir o caminho):
-- RESTORE VERIFYONLY FROM DISK = N'C:\caminho\LAMGestRestaurantDB_....bak' WITH CHECKSUM;
--      c) Restaurar (substitui a base actual; o que foi gravado depois da cópia perde-se):
-- USE master;
-- ALTER DATABASE LAMGestRestaurantDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
-- RESTORE DATABASE LAMGestRestaurantDB FROM DISK = N'C:\caminho\LAMGestRestaurantDB_....bak' WITH REPLACE, CHECKSUM, STATS = 10;
-- ALTER DATABASE LAMGestRestaurantDB SET MULTI_USER;
-- DBCC CHECKDB (N'LAMGestRestaurantDB') WITH NO_INFOMSGS;
GO

-- 10.3 Reparação SEM perda de dados (só se o CHECKDB indicou «repair_rebuild»)
-- USE master;
-- ALTER DATABASE LAMGestRestaurantDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
-- DBCC CHECKDB (N'LAMGestRestaurantDB', REPAIR_REBUILD) WITH NO_INFOMSGS, ALL_ERRORMSGS;
-- ALTER DATABASE LAMGestRestaurantDB SET MULTI_USER;
GO

-- 10.4 ÚLTIMO RECURSO, sem cópia de segurança: reparação COM perda de dados.
--      Pode apagar páginas inteiras (pedidos, pagamentos, documentos). Antes: copiar os ficheiros
--      .mdf/.ldf com o SQL Server parado e falar com o suporte. Depois: conferir os totais do período.
-- USE master;
-- ALTER DATABASE LAMGestRestaurantDB SET EMERGENCY;          -- só se a base estiver SUSPECT
-- ALTER DATABASE LAMGestRestaurantDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
-- DBCC CHECKDB (N'LAMGestRestaurantDB', REPAIR_ALLOW_DATA_LOSS) WITH NO_INFOMSGS, ALL_ERRORMSGS;
-- ALTER DATABASE LAMGestRestaurantDB SET MULTI_USER;
-- ALTER DATABASE LAMGestRestaurantDB SET ONLINE;
GO
