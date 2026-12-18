using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Assetly.Aplicacao.Servico;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// CEP, CNPJ, FIPE, câmbio e feriados na interface: o botão onde a informação é usada, o preenchimento automático (só se o
/// usuário ligou em Configurações) e o aviso do que é enviado antes da primeira vez. Sem botão nem escolha, nada é consultado.
/// </summary>
internal static class ServicosOnlineApoio
{
    internal static string Nome(ServicoOnline servico) => servico switch
    {
        ServicoOnline.Cep => "Endereço pelo CEP",
        ServicoOnline.Cnpj => "Nome da empresa pelo CNPJ",
        ServicoOnline.Fipe => "Tabela FIPE (valor dos veículos)",
        ServicoOnline.Cambio => "Câmbio (bens e contas em outra moeda)",
        _ => "Feriados nacionais (dias úteis)"
    };

    /// <summary>Na primeira vez, mostra o que é enviado e a quem; só segue se o usuário concordar.</summary>
    internal static bool AceitarAviso(ContextoAplicacao contexto, ServicoOnline servico)
    {
        var servicos = contexto.ServicosOnline();
        if (servicos.Configuracao(servico).AvisoAceito)
        {
            return true;
        }

        if (!MostrarConfirmacao(Nome(servico), $"{servicos.Declaracao(servico)}\n\nDeseja continuar?", "Consultar"))
        {
            return false;
        }

        servicos.AceitarAviso(servico);
        return true;
    }

    /// <summary>Campo de CEP com o botão "Buscar"; preenche logradouro, bairro, cidade e UF vazios (ou todos, pelo botão).</summary>
    internal static FrameworkElement CampoCep(ContextoAplicacao contexto, TextBox cep, TextBox logradouro, TextBox complemento, TextBox bairro, TextBox cidade, TextBox uf)
    {
        void Preencher(bool pedido)
        {
            var endereco = Consultar(() => contexto.ServicosOnline().ConsultarCepAsync(cep.Text, CancellationToken.None));
            if (endereco is null)
            {
                if (pedido)
                {
                    MostrarInformacao("CEP não encontrado", "O ViaCEP não encontrou esse CEP. Confira os números ou preencha o endereço à mão.");
                }

                return;
            }

            void Colocar(TextBox campo, string valor)
            {
                if (valor.Length > 0 && (pedido || string.IsNullOrWhiteSpace(campo.Text)))
                {
                    campo.Text = valor;
                }
            }

            Colocar(logradouro, endereco.Logradouro);
            Colocar(complemento, endereco.Complemento);
            Colocar(bairro, endereco.Bairro);
            Colocar(cidade, endereco.Cidade);
            Colocar(uf, endereco.Uf);
            cep.Text = endereco.Cep.Length > 0 ? endereco.Cep : cep.Text;
        }

        cep.LostFocus += (_, _) =>
        {
            if (Digitos(cep.Text).Length == 8 && string.IsNullOrWhiteSpace(logradouro.Text) && Automatico(contexto, ServicoOnline.Cep))
            {
                AcoesApoio.ExecutarComTratamento(() => Preencher(pedido: false));
            }
        };
        return CampoComBotao(cep, "Buscar", "Busca o endereço pelo CEP (ViaCEP)", () =>
        {
            if (AceitarAviso(contexto, ServicoOnline.Cep))
            {
                Preencher(pedido: true);
            }
        });
    }

    /// <summary>Campo de CNPJ com o botão "Buscar"; preenche o nome (vazio, ou sempre pelo botão).</summary>
    internal static FrameworkElement CampoCnpj(ContextoAplicacao contexto, TextBox documento, TextBox nome)
    {
        void Preencher(bool pedido)
        {
            var empresa = Consultar(() => contexto.ServicosOnline().ConsultarCnpjAsync(documento.Text, CancellationToken.None));
            if (empresa is null)
            {
                if (pedido)
                {
                    MostrarInformacao("CNPJ não encontrado", "A Receita Federal não tem esse CNPJ (ou ele foi digitado errado).");
                }

                return;
            }

            if (pedido || string.IsNullOrWhiteSpace(nome.Text))
            {
                nome.Text = empresa.Nome;
            }
        }

        documento.LostFocus += (_, _) =>
        {
            if (Digitos(documento.Text).Length == 14 && string.IsNullOrWhiteSpace(nome.Text) && Automatico(contexto, ServicoOnline.Cnpj))
            {
                AcoesApoio.ExecutarComTratamento(() => Preencher(pedido: false));
            }
        };
        return CampoComBotao(documento, "Buscar", "Busca o nome da empresa pelo CNPJ (BrasilAPI, dados públicos da Receita)", () =>
        {
            if (Digitos(documento.Text).Length != 14)
            {
                throw new ArgumentException("digite um CNPJ (14 números) — CPF não é consultado.");
            }

            if (AceitarAviso(contexto, ServicoOnline.Cnpj))
            {
                Preencher(pedido: true);
            }
        });
    }

    /// <summary>"Obter agora" de câmbio, feriados e FIPE (Configurações, Patrimônio, Automóveis).</summary>
    internal static void ObterAgora(ContextoAplicacao contexto, ServicoOnline servico, Action? depois = null)
    {
        if (!AceitarAviso(contexto, servico))
        {
            return;
        }

        OperacaoEmSegundoPlano.ComEspera($"Consultando: {Nome(servico).ToLowerInvariant()}…", () => Executar(contexto, servico), quantidade =>
        {
            contexto.NotificarAlteracao();
            depois?.Invoke();
            MostrarInformacao(Nome(servico), servico switch
            {
                ServicoOnline.Cambio => quantidade == 0 ? "Nenhuma moeda estrangeira em uso (bens, contas e investimentos estão em reais)." : $"{quantidade} moeda(s) atualizada(s) pelo câmbio oficial (PTAX).",
                ServicoOnline.Feriados => $"{quantidade} feriado(s) nacional(is) deste ano e do próximo.",
                _ => quantidade == 0 ? "Nenhum veículo ligado à FIPE. Use \"Tabela FIPE…\" em Automóveis." : $"{quantidade} veículo(s) com o valor da FIPE atualizado."
            });
        });
    }

    /// <summary>No ciclo de atualização da tela principal: só o que o usuário ligou e já está na hora.</summary>
    internal static void ObterDevidos(ContextoAplicacao contexto)
    {
        var devidos = contexto.ServicosOnline().Devidos(DateTimeOffset.Now);
        if (devidos.Count == 0)
        {
            return;
        }

        OperacaoEmSegundoPlano.Silenciosa(() =>
        {
            var algum = false;
            foreach (var servico in devidos)
            {
                try
                {
                    Executar(contexto, servico);
                    algum = true;
                }
                catch (Exception excecao) when (excecao is HttpRequestException or TaskCanceledException)
                {
                    // Sem internet agora: tenta de novo no próximo ciclo.
                }
            }

            return algum;
        }, algum =>
        {
            if (algum)
            {
                contexto.NotificarAlteracao();
            }
        });
    }

    private static int Executar(ContextoAplicacao contexto, ServicoOnline servico)
    {
        var servicos = contexto.ServicosOnline();
        var quantidade = servico switch
        {
            ServicoOnline.Cambio => servicos.AtualizarCambioAsync(DateTimeOffset.Now, CancellationToken.None).GetAwaiter().GetResult(),
            ServicoOnline.Feriados => servicos.AtualizarFeriadosAsync(DateTimeOffset.Now, CancellationToken.None).GetAwaiter().GetResult(),
            ServicoOnline.Fipe => servicos.AtualizarFipeAsync(DateTimeOffset.Now, CancellationToken.None).GetAwaiter().GetResult(),
            _ => 0
        };
        if (servico == ServicoOnline.Feriados)
        {
            contexto.CarregarFeriados();
        }

        return quantidade;
    }

    internal static bool Automatico(ContextoAplicacao contexto, ServicoOnline servico) =>
        contexto.ServicosOnline().Configuracao(servico) is { Automatico: true, AvisoAceito: true };

    /// <summary>Consulta curta (CEP, CNPJ, FIPE) com o cursor de espera; falha de rede vira mensagem. A consulta começa na
    /// thread da interface (pode ler os campos da tela) e continua fora dela.</summary>
    internal static T? Consultar<T>(Func<Task<T?>> consulta) where T : class
    {
        var anterior = Mouse.OverrideCursor;
        Mouse.OverrideCursor = Cursors.Wait;
        var contexto = SynchronizationContext.Current;
        try
        {
            // Sem o contexto da interface, cada await segue numa thread de fundo: esperar aqui não trava a tela num deadlock.
            SynchronizationContext.SetSynchronizationContext(null);
            Task<T?> tarefa;
            try
            {
                tarefa = consulta();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(contexto);
            }

            return tarefa.GetAwaiter().GetResult();
        }
        catch (Exception excecao) when (excecao is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("não foi possível consultar agora (sem internet ou serviço fora do ar). Tente de novo mais tarde.", excecao);
        }
        finally
        {
            Mouse.OverrideCursor = anterior;
        }
    }

    /// <summary>O campo ocupa a largura e o botão fica à direita dele.</summary>
    internal static FrameworkElement CampoComBotao(TextBox campo, string texto, string dica, Action acao)
    {
        var botao = AcoesApoio.BotaoSecundario(texto, acao);
        botao.ToolTip = dica;
        botao.Margin = new Thickness(6, 0, 0, 0);
        var linha = new Grid();
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(botao, 1);
        linha.Children.Add(campo);
        linha.Children.Add(botao);
        return linha;
    }

    private static string Digitos(string? texto) => new((texto ?? string.Empty).Where(char.IsDigit).ToArray());
}
