# AutoFipe

Controle pessoal de veículos com acompanhamento do valor na **Tabela FIPE**, com histórico mês a mês.

## Por que este projeto existe

Este é um projeto de **uso pessoal**. Serve para eu acompanhar o valor dos meus carros (os velhos, inclusive)
e mandar de vez em quando um histórico de quanto eles valem. Não é um produto e não tem suporte: é uma ferramenta
que resolve um problema meu. Se ela for útil para você também, fique à vontade.

O que ele faz:

- **Cadastro de veículos:** marca, modelo, placa, ano, cor, RENAVAM e código FIPE.
- **Busca automática mensal da cotação FIPE**, feita por um serviço em segundo plano.
- **Dashboard por veículo**, com gráfico da evolução do valor, variação no período e maior valor.
- **Lançamento manual de valores:**
  - valores FIPE de meses antigos, que a API gratuita não devolve;
  - outros valores, como propostas e avaliações.
- **Exportação para Excel** (uma aba por carro), pronta para mandar o histórico para alguém.
- **Exportação e importação do banco**, para backup.
- **Log das consultas à API.**

## Feito com Claude

Fiz o projeto com a ajuda do **[Claude.AI](https://claude.ai)**, o assistente de IA da Anthropic, usado pelo
Claude Code. O código, as telas, os scripts de instalação e esta documentação foram escritos em conversa com ele,
com as minhas decisões sobre o que fazer e como o app deve se comportar.

## A API FIPE

A Tabela FIPE é publicada todo mês pela **Fundação Instituto de Pesquisas Econômicas (FIPE)** e é a referência
nacional de preço médio de veículos. O site oficial é <https://veiculos.fipe.org.br>.

O AutoFipe não consulta o site da FIPE diretamente. Ele usa a **FIPE API v2** do projeto **Parallelum**, mantida por
Deivid Fortuna. É uma API REST pública e **não oficial**, que devolve em JSON os dados da tabela oficial.

| | |
|---|---|
| **URL base** | `https://fipe.parallelum.com.br/api/v2/` (configurável em `Fipe:BaseUrl`) |
| **Documentação** | <https://deividfortuna.github.io/fipe/v2/> |
| **Sem token** | 500 requisições por dia; o histórico vem só dos últimos meses |
| **Com token** | limites maiores e histórico mais longo; enviado no header `X-Subscription-Token` |

Endpoints usados (`{tipo}` é `cars`, `motorcycles` ou `trucks`):

| Endpoint | Para quê |
|---|---|
| `{tipo}/{codigoFipe}/years` | lista as versões (ano-modelo + combustível) de um código FIPE |
| `{tipo}/{codigoFipe}/years/{codigoAno}` | valor atual, marca, modelo e mês de referência de uma versão |
| `{tipo}/{codigoFipe}/years/{codigoAno}/history` | histórico de valores da versão |

O token é opcional. Para usar um, configure `Fipe:Token` no `appsettings.json` do Worker ou a variável de ambiente
`AUTOFIPE_FIPE_TOKEN`. O token nunca é gravado no log. Todas as chamadas vão com o User-Agent genérico
`AutoFipe/1.0`.

### Como a consulta funciona

A consulta usa só três dados do veículo: **tipo**, **código FIPE** e **versão** (ano-modelo + combustível).
Marca e modelo são texto livre. O botão **Buscar na FIPE**, no cadastro, preenche os dois com os nomes oficiais
e lista as versões do código. Quando o mesmo ano tem mais de uma versão (por exemplo, Gasolina e Álcool), o
cadastro pede que você escolha uma. Um veículo sem versão escolhida usa a primeira versão do ano cadastrado.

Na primeira consulta de um veículo, o histórico que a API devolve (alguns meses) também é gravado. Valores
FIPE mais antigos podem ser lançados à mão em **Incluir cotação → Valor FIPE**, informando mês, ano e valor.
Eles entram na série FIPE do gráfico. Se mais tarde a API trouxer o mesmo mês, o valor é confirmado ou corrigido,
sem criar duplicata. A opção **Outro valor** serve para propostas, avaliações e afins: tem data completa e
aparece como pontos laranja no gráfico.

### Log da API

Toda chamada HTTP à API, feita pelo App ou pelo Worker, é gravada na tabela `ApiLogs` com:

- método, URL e parâmetros;
- headers enviados e recebidos (os sensíveis, como o token, ficam mascarados);
- status e corpo da resposta (até 256 KB);
- duração e erros de rede.

A tela **Log da API** permite buscar, filtrar por origem e por erros, ver os detalhes e copiá-los. Nela também
ficam as opções de limpeza (gravadas no banco, valem para App e Worker):

- **Manter por N dias:** prazo de retenção, com padrão de 30 dias.
- **Limpeza automática:** ligada por padrão. Quando ligada, os registros mais antigos que o prazo são apagados ao
  abrir o App, a cada ciclo do Worker e quando um novo prazo é salvo. Desligada, nada é apagado sozinho.
- **Reciclar agora:** apaga na hora os registros mais antigos que o número de dias informado, mesmo com a
  limpeza automática desligada. Pede confirmação, dizendo quantos registros serão excluídos.
- **Excluir tudo:** apaga todo o log, também com confirmação.

## Tecnologia

Tudo em **C# / .NET 10**, rodando em Linux e Windows.

| Projeto | O que faz |
|---|---|
| `AutoFipe.Core` | Modelos, EF Core + SQLite (migrations), cliente da API FIPE, log da API e serviços de consulta e backup |
| `AutoFipe.App` | App desktop: cadastro, dashboard com gráfico, cotações manuais, log, exportar/importar e exportar para Excel |
| `AutoFipe.Worker` | Serviço em segundo plano que busca a cotação FIPE do mês para cada veículo |

Bibliotecas principais:

- **[Avalonia UI](https://avaloniaui.net) 11.3**: interface desktop multiplataforma (XAML, tema Fluent, claro ou escuro).
- **[CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) 8.4**: padrão MVVM, com
  propriedades e comandos gerados por source generators.
- **[Entity Framework Core](https://learn.microsoft.com/ef/core/) 10 + SQLite**: banco local em arquivo, modo WAL,
  com migrations aplicadas automaticamente ao iniciar.
- **[LiveCharts2](https://livecharts.dev) 2.2** (SkiaSharp): gráfico do dashboard.
- **[ClosedXML](https://github.com/ClosedXML/ClosedXML) 0.105**: geração das planilhas Excel.
- **Microsoft.Extensions.Hosting**: o Worker é um *hosted service*, que pode rodar como serviço do systemd ou do
  Windows, e usa `HttpClient` com um `DelegatingHandler` para o log da API.

Os identificadores são GUID versão 7 (`Guid.CreateVersion7()`), gerados no C#.

## Como rodar com .NET

### Pré-requisitos

- **[.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)**. Confira com `dotnet --version`.
- **Linux:** um ambiente gráfico (X11 ou Wayland via XWayland). As fontes e o SkiaSharp já vêm nos pacotes NuGet.
- **Windows:** nada além do SDK.

### Compilar e executar

```bash
git clone <url-do-repositorio> AutoFipe
cd AutoFipe

dotnet restore
dotnet build

# App desktop
dotnet run --project AutoFipe.App

# Worker (em outro terminal; busca as cotações do mês e fica verificando de tempos em tempos)
dotnet run --project AutoFipe.Worker
```

O banco é criado sozinho na primeira execução. Não é preciso rodar o Worker para usar o App: a cotação também pode
ser consultada pelo botão **Consultar FIPE** no dashboard de cada veículo.

### Banco de dados

App e Worker usam o mesmo arquivo SQLite:

- Linux: `~/.local/share/AutoFipe/autofipe.db`
- Windows: `%LOCALAPPDATA%\AutoFipe\autofipe.db`

Para usar outro caminho, defina a variável `AUTOFIPE_DB` (nos dois) ou `Database:Path` no `appsettings.json` do
Worker. Isso é útil para testar sem mexer no banco de verdade:

```bash
AUTOFIPE_DB=/tmp/autofipe-teste.db dotnet run --project AutoFipe.App
```

Para criar uma nova migration (precisa da ferramenta `dotnet-ef`, instalada com `dotnet tool install -g dotnet-ef`):

```bash
dotnet ef migrations add NomeDaMigration --project AutoFipe.Core -o Data/Migrations
```

### Configuração do Worker

Fica em `AutoFipe.Worker/appsettings.json`:

| Chave | Padrão | Significado |
|---|---|---|
| `Database:Path` | vazio | caminho do banco (vazio = caminho padrão) |
| `Fipe:BaseUrl` | `https://fipe.parallelum.com.br/api/v2/` | endereço da API |
| `Fipe:Token` | vazio | token opcional da API |
| `Agendamento:IntervaloVerificacaoHoras` | 6 | de quanto em quanto tempo procura veículos sem a cotação do mês |
| `Agendamento:IntervaloRetentativaHoras` | 24 | espera antes de tentar de novo quando a FIPE ainda não publicou o mês |
| `Agendamento:PausaEntreConsultasSegundos` | 2 | pausa entre um veículo e outro |

## Funcionamento

### Agendamento do Worker

A cada `IntervaloVerificacaoHoras`, o Worker procura os veículos que:

- têm código FIPE;
- estão com a **busca automática mensal** ligada (chave no cadastro, ligada por padrão);
- ainda **não têm a cotação FIPE do mês corrente**.

Esses veículos são consultados. A FIPE publica a tabela nos primeiros dias úteis do mês. Enquanto a API ainda
devolver o mês anterior, o veículo é tentado de novo depois de `IntervaloRetentativaHoras`. Assim cada veículo
recebe uma cotação por mês, mesmo que a máquina fique desligada no dia 1º.

### Regras das cotações

O `AutoFipeDbContext` aplica estas regras ao salvar, tanto no App quanto no Worker:

- **O mês de uma cotação existente nunca muda.** Num "outro valor", só o dia pode mudar, dentro do mesmo mês.
- `ModificadoEm` registra a última alteração do **valor**. Editar outros campos não altera essa data.

### Dashboard

O período do gráfico tem três modos:

- **Últimos:** 12, 24, 36, 48 ou 60 meses. Ao abrir o app, começa em 12.
- **Ano:** do ano atual até o primeiro ano com cotação do veículo.
- **Tudo.**

Os meses e o ano são escolhidos no menu ao lado dos botões. O período escolhido também define os indicadores de
variação e de maior valor.

### Exportar e importar

- **Exportar** gera uma cópia consistente do banco (`VACUUM INTO`), mesmo com o Worker rodando.
- **Importar** substitui todos os dados atuais pelos do arquivo, numa única transação. Arquivos de versões
  anteriores são atualizados para o esquema atual. O log da API não é substituído.
- **Exportar para Excel** gera um `.xlsx` com uma aba por veículo: dados do carro e a tabela de cotações em ordem
  cronológica, com origem, variação (R$ e %) e o valor FIPE usado na comparação. A planilha não pode ser importada
  de volta.

### Aparência

O tema (sistema, claro ou escuro) é trocado na barra lateral e fica salvo em `tema.txt`, na mesma pasta do banco
padrão.

## Instalar

Os instaladores publicam App e Worker *self-contained*: depois de instalados, não dependem do .NET. Para instalar,
porém, é preciso ter o SDK.

### Linux

```bash
deploy/install.sh            # publica App e Worker, cria o atalho no menu e ativa o serviço
deploy/install.sh --linger   # o mesmo, e o serviço sobe com a máquina mesmo sem login
deploy/uninstall.sh          # remove tudo, mas mantém o banco de dados
deploy/uninstall.sh --remover-dados   # remove também o banco (irreversível)
```

A instalação é por usuário, sem sudo:

- os arquivos ficam em `~/.local/opt/autofipe` (ou em `AUTOFIPE_PREFIX`);
- o app aparece como "AutoFipe" no menu de aplicativos e pode ser aberto pelo comando `autofipe`;
- o Worker vira o serviço de usuário `autofipe-worker` do systemd.

Rodar `deploy/install.sh` de novo atualiza a instalação. Configurações próprias do Worker devem ficar em
`~/.local/opt/autofipe/worker/appsettings.Production.json`, que nunca é sobrescrito.

```bash
systemctl --user status autofipe-worker      # situação do serviço
journalctl --user -u autofipe-worker -f      # logs do Worker
```

### Windows

Num PowerShell aberto na pasta do projeto (não precisa ser administrador):

```powershell
powershell -ExecutionPolicy Bypass -File .\deploy\install.ps1                         # instala/atualiza
powershell -ExecutionPolicy Bypass -File .\deploy\install.ps1 -AtalhoAreaDeTrabalho   # + atalho na Área de Trabalho
powershell -ExecutionPolicy Bypass -File .\deploy\uninstall.ps1                       # remove, mantendo o banco
powershell -ExecutionPolicy Bypass -File .\deploy\uninstall.ps1 -RemoverDados         # remove também o banco
```

- **Arquivos e atalhos:** ficam em `%LOCALAPPDATA%\Programs\AutoFipe` (ou em `AUTOFIPE_PREFIX`). O app ganha atalho
  no Menu Iniciar e uma entrada em **Configurações → Aplicativos**, que também desinstala.
- **Worker:** roda em segundo plano, sem janela, por uma **tarefa agendada do usuário que inicia no logon**
  ("AutoFipe Worker", no Agendador de Tarefas), com reinício automático em caso de falha. Se o Windows não deixar
  criar a tarefa, o instalador usa um atalho na pasta Inicializar.
- **Por que não um Serviço do Windows:** ele rodaria com outra conta e, portanto, usaria outro banco de dados.
- **Erros do Worker:** aparecem no Visualizador de Eventos (Logs do Windows → Aplicativo). As consultas ficam no
  Log da API do App.

## Aviso

Os valores vêm da Tabela FIPE por meio de uma API de terceiros e servem como referência, não como avaliação oficial.
Este projeto não tem ligação com a FIPE nem com o Parallelum.
