# Bakko

Backup simples de PostgreSQL para Windows. C# + .NET 10 + WPF.

> Para instalar em outra máquina, veja o **[Guia de instalação](INSTALACAO.md)**.

## Estrutura

| Projeto | O que faz |
|---|---|
| `src/Bakko.Core` | Modelos, SQLite (Dapper), criptografia de senhas (DPAPI), agendamento (Cronos), motor do `pg_dump` e retenção |
| `src/Bakko.Service` | Serviço do Windows "Bakko": a cada 20 s executa as rotinas vencidas |
| `src/Bakko.App` | Interface WPF (MVVM com CommunityToolkit.Mvvm) |

O app grava a configuração e o serviço só lê e executa. Os dois compartilham `C:\ProgramData\Bakko`:

- `bakko.db` — servidores, rotinas, histórico e configurações
- `logs\app-AAAAMMDD.log` e `logs\service-AAAAMMDD.log`

A variável de ambiente `BAKKO_DATA_DIR` troca essa pasta (útil para testes).

## Rodar em desenvolvimento

```powershell
dotnet build Bakko.sln
.\src\Bakko.App\bin\Debug\net10.0-windows\Bakko.exe
```

O `Bakko.Service.exe` é copiado para a mesma pasta do app. Ele pode ser instalado em **Configurações → Instalar e iniciar serviço** (pede permissão de administrador) ou rodado direto no console para depurar.

## Logo e ícone

A logo é vetorial e fica em `src/Bakko.App/Themes/Logo.xaml`. Ela é a fonte única: a barra lateral desenha a logo direto desse arquivo, e o `Assets/Bakko.ico` (16 a 256 px, usado no app e no serviço) é gerado a partir dele. Depois de alterar a logo, regenere o ícone:

```powershell
dotnet run --project tools\Bakko.IconGen
```

## Como funciona um backup

1. Para cada banco da rotina, roda `pg_dump --format=custom|plain --compress=N` gravando em `destino\servidor\banco\banco_AAAAMMDD_HHMMSS.dump.partial`.
2. A senha vai pela variável `PGPASSWORD` do processo filho, então nunca aparece na linha de comando.
3. Se der certo, renomeia o arquivo (tira o `.partial`) e apaga os mais antigos além da retenção configurada.
4. Cada banco vira uma linha no histórico. O status da rotina fica Sucesso, Parcial ou Falhou.

O `pg_dump` é detectado no registro do instalador oficial, em `C:\PostgreSQL\*`, em `Program Files\PostgreSQL\*` e no PATH, sempre na versão mais nova encontrada. Também dá para informar a pasta manualmente.
