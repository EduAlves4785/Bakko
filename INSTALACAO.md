# Instalação do Bakko

Guia para instalar o Bakko em outro computador ou servidor Windows.

- [1. O que é necessário](#1-o-que-é-necessário)
- [2. Gerar o pacote (na máquina de desenvolvimento)](#2-gerar-o-pacote-na-máquina-de-desenvolvimento)
- [3. Instalar na máquina de destino](#3-instalar-na-máquina-de-destino)
- [4. Configurar o primeiro backup](#4-configurar-o-primeiro-backup)
- [5. Backup de um servidor PostgreSQL remoto](#5-backup-de-um-servidor-postgresql-remoto)
- [6. Atualizar, migrar e desinstalar](#6-atualizar-migrar-e-desinstalar)
- [7. Problemas comuns](#7-problemas-comuns)

---

## 1. O que é necessário

| Requisito | Obrigatório? | Observação |
|---|---|---|
| **Windows 10 (1809+) ou 11, 64 bits**, ou **Windows Server 2019+** | Sim | |
| **Visual C++ Redistributable 2015-2022 (x64)** | Sim | O `pg_dump` precisa do `vcruntime140.dll`. A maioria das máquinas já tem. |
| **pg_dump / pg_restore** (ferramentas do PostgreSQL) | Sim | Vêm embutidos no pacote (seção 2.2) ou de uma instalação do PostgreSQL na máquina. |
| **.NET 10 Desktop Runtime (x64)** | Só no pacote "leve" | O pacote completo (recomendado) já leva o .NET junto. |
| **Permissão de administrador** | Só na instalação | Para copiar para `C:\Program Files` e registrar o serviço do Windows. |
| **Acesso de rede ao PostgreSQL** | Se o servidor for remoto | Porta liberada e regra no `pg_hba.conf` (seção 5). |

> **Versão do pg_dump:** use um `pg_dump` da **mesma versão ou mais novo** que o servidor mais novo do qual você vai fazer backup. O `pg_dump` 14 copia servidores 9.x a 14, mas **não** copia um servidor 15 ou 16.

### Onde baixar

| Item | Download | Pelo winget (PowerShell como administrador) |
|---|---|---|
| Visual C++ Redistributable x64 | https://aka.ms/vs/17/release/vc_redist.x64.exe | `winget install Microsoft.VCRedist.2015+.x64` |
| .NET 10 Desktop Runtime x64 | https://dotnet.microsoft.com/download/dotnet/10.0 | `winget install Microsoft.DotNet.DesktopRuntime.10` |
| PostgreSQL (se não for embutir o pg_dump) | https://www.postgresql.org/download/windows/ | `winget install PostgreSQL.PostgreSQL.14` |

---

## 2. Gerar o pacote (na máquina de desenvolvimento)

Precisa do **.NET 10 SDK** só aqui. A máquina de destino não precisa do SDK.

### 2.1 Publicar o aplicativo

**Pacote completo (recomendado).** Inclui o .NET, então a máquina de destino não precisa ter o .NET instalado. Tamanho: ~145 MB.

```powershell
dotnet publish C:\Users\edual\Downloads\Bakko\src\Bakko.App -c Release -r win-x64 --self-contained true -o C:\Users\edual\Downloads\Bakko\publish
```

**Pacote leve (alternativa).** Fica bem menor, mas exige o **.NET 10 Desktop Runtime** instalado na máquina de destino.

```powershell
dotnet publish C:\Users\edual\Downloads\Bakko\src\Bakko.App -c Release -r win-x64 --self-contained false -o C:\Users\edual\Downloads\Bakko\publish
```

Nos dois casos, o `Bakko.Service.exe` (serviço de agendamento) é gerado na mesma pasta que o `Bakko.exe`.

> Não use a pasta `bin\Debug`. Ela é um build de desenvolvimento e depende do .NET instalado.

### 2.2 Embutir o pg_dump (recomendado)

Assim o Bakko funciona mesmo onde não há PostgreSQL instalado. Ele procura primeiro em `pgsql\bin`, ao lado do `Bakko.exe`.

São necessários **9 arquivos (~7 MB)** da pasta `bin` do PostgreSQL:

| Arquivo | Para quê |
|---|---|
| `pg_dump.exe` | Gera os backups |
| `pg_restore.exe` | Restaura backups `.dump` |
| `libpq.dll` | Conexão com o PostgreSQL |
| `libssl-1_1-x64.dll`, `libcrypto-1_1-x64.dll` | Conexões com SSL |
| `libintl-9.dll`, `libiconv-2.dll` | Mensagens e codificação de texto |
| `libwinpthread-1.dll` | Threads |
| `zlib1.dll` | Compressão |

> Essa lista vale para o PostgreSQL **14** (instalador oficial). Outras versões podem usar nomes diferentes. Por exemplo, o PostgreSQL 15+ usa `libssl-3-x64.dll` e `libcrypto-3-x64.dll`.

Para copiar a partir da instalação local (`C:\PostgreSQL\14\bin`):

```powershell
$origem  = 'C:\PostgreSQL\14\bin'
$destino = 'C:\Users\edual\Downloads\Bakko\publish\pgsql\bin'
New-Item -ItemType Directory -Force $destino | Out-Null
'pg_dump.exe','pg_restore.exe','libpq.dll','libssl-1_1-x64.dll','libcrypto-1_1-x64.dll','libintl-9.dll','libiconv-2.dll','libwinpthread-1.dll','zlib1.dll' |
    ForEach-Object { Copy-Item (Join-Path $origem $_) $destino }
& "$destino\pg_dump.exe" --version
```

O último comando deve mostrar `pg_dump (PostgreSQL) 14.x`.

### 2.3 Resultado

```
publish\
├── Bakko.exe              ← aplicativo
├── Bakko.Service.exe      ← serviço de agendamento
├── pgsql\bin\             ← pg_dump embutido (opcional)
└── ... (demais arquivos .dll / .json — copie todos)
```

Compacte a pasta `publish` inteira em um `.zip` para levar à outra máquina.

---

## 3. Instalar na máquina de destino

### 3.1 Pré-requisitos

1. Instale o **Visual C++ Redistributable x64**, se ainda não tiver (veja a seção 1).
2. Só no **pacote leve**: instale o **.NET 10 Desktop Runtime x64**.
3. Se **não** embutiu o pg_dump: instale o PostgreSQL ou só as ferramentas de linha de comando.

### 3.2 Copiar os arquivos

Extraia o conteúdo para uma **pasta definitiva**. A sugestão é:

```
C:\Program Files\Bakko
```

> **Importante:** escolha a pasta definitiva **antes** de instalar o serviço. O serviço do Windows guarda o caminho completo do `Bakko.Service.exe`. Se a pasta mudar depois, remova o serviço e instale de novo.

### 3.3 Atalho no menu Iniciar (opcional)

Execute no PowerShell como administrador:

```powershell
$atalho = (New-Object -ComObject WScript.Shell).CreateShortcut("$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Bakko.lnk")
$atalho.TargetPath = 'C:\Program Files\Bakko\Bakko.exe'
$atalho.WorkingDirectory = 'C:\Program Files\Bakko'
$atalho.Save()
```

### 3.4 Instalar o serviço de agendamento

O serviço faz os backups nos horários configurados, mesmo com o aplicativo fechado e sem ninguém logado.

**Pelo aplicativo (mais fácil):** abra o Bakko e vá em **Configurações → Instalar e iniciar serviço**. O Windows vai pedir permissão de administrador.

**Pelo PowerShell (como administrador)**, se preferir:

```powershell
New-Service -Name 'Bakko' -BinaryPathName '"C:\Program Files\Bakko\Bakko.Service.exe"' -DisplayName 'Bakko - Backup PostgreSQL' -StartupType Automatic -Description 'Executa os backups agendados de PostgreSQL configurados no Bakko.'
sc.exe failure Bakko reset= 86400 actions= restart/60000/restart/60000/restart/60000
Start-Service Bakko
```

Para conferir: abra **Serviços** (`services.msc`) e procure por "Bakko - Backup PostgreSQL". O status deve ser "Em execução" e a inicialização "Automático". Se o serviço falhar, o Windows o reinicia sozinho depois de 1 minuto.

---

## 4. Configurar o primeiro backup

1. **Configurações:** confira o quadro "Ferramentas do PostgreSQL". Ele deve estar verde, mostrando a versão do `pg_dump` encontrada.
2. **Configurações:** ajuste a **pasta padrão para novas rotinas**, por exemplo `D:\Backups`, e clique em **Salvar configurações**.
3. **Servidores → Novo servidor:** informe host, porta, usuário e senha. Clique em **Testar conexão** e depois em **Salvar**.
4. **Rotinas de backup → Nova rotina:** escolha o servidor, os bancos, a frequência, a pasta e a retenção. Clique em **Salvar rotina**.
5. Clique em **Executar agora** no cartão da rotina e confira o resultado no **Histórico**.

Os arquivos ficam organizados assim:

```
D:\Backups\<servidor>\<banco>\<banco>_AAAAMMDD_HHMMSS.dump
```

### Recomendações

- **Destino em disco local.** O serviço roda como *Sistema Local*, que não tem acesso a pastas de rede (`\\servidor\pasta`) nem a unidades mapeadas.
- **Usuário do PostgreSQL** com permissão de leitura em todos os bancos e objetos copiados. O `postgres` ou um superusuário é o mais simples.
- **Faça um teste de restauração** de vez em quando:

```powershell
& "C:\Program Files\Bakko\pgsql\bin\pg_restore.exe" --list "D:\Backups\...\arquivo.dump"
```

---

## 5. Backup de um servidor PostgreSQL remoto

Quando o Bakko está em uma máquina e o PostgreSQL em outra, é preciso liberar o acesso **no servidor do PostgreSQL**:

1. Em `postgresql.conf`, aceite conexões externas:

   ```
   listen_addresses = '*'
   ```

2. Em `pg_hba.conf`, libere o IP da máquina do Bakko (troque pelo IP real):

   ```
   host    all    postgres    192.168.0.50/32    scram-sha-256
   ```

3. Reinicie o serviço do PostgreSQL.
4. Libere a porta no firewall do servidor (padrão 5432):

   ```powershell
   New-NetFirewallRule -DisplayName 'PostgreSQL' -Direction Inbound -Protocol TCP -LocalPort 5432 -Action Allow
   ```

Depois teste em **Servidores → Testar conexão**.

---

## 6. Atualizar, migrar e desinstalar

### Atualizar para uma nova versão

Execute no PowerShell como administrador:

```powershell
Stop-Service Bakko
# feche o Bakko.exe, se estiver aberto
# substitua os arquivos em C:\Program Files\Bakko pelos do novo pacote
Start-Service Bakko
```

As configurações e o histórico **não** são afetados, porque ficam em `C:\ProgramData\Bakko`.

### Onde ficam os dados

| Caminho | Conteúdo |
|---|---|
| `C:\ProgramData\Bakko\bakko.db` | Servidores, rotinas, histórico e configurações |
| `C:\ProgramData\Bakko\logs\` | `app-AAAAMMDD.log` e `service-AAAAMMDD.log` |

### Levar a configuração para outra máquina

1. Na máquina nova, abra o Bakko uma vez e feche. Isso cria a pasta de dados.
2. Pare o serviço, se ele já estiver instalado.
3. Copie o `bakko.db` da máquina antiga para `C:\ProgramData\Bakko\`.
4. Abra o Bakko e **digite de novo a senha de cada servidor**.

> As senhas são criptografadas pelo Windows e só podem ser lidas na máquina onde foram gravadas. Os demais dados (rotinas, horários, histórico) vêm normalmente.

### Desinstalar

Execute no PowerShell como administrador:

```powershell
Stop-Service Bakko -ErrorAction SilentlyContinue
sc.exe delete Bakko
Remove-Item -Recurse -Force 'C:\Program Files\Bakko'
Remove-Item -Force "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Bakko.lnk" -ErrorAction SilentlyContinue
# opcional: apaga configurações e histórico (os arquivos de backup NÃO são apagados)
Remove-Item -Recurse -Force 'C:\ProgramData\Bakko'
```

---

## 7. Problemas comuns

| Sintoma | Causa provável | Solução |
|---|---|---|
| O `Bakko.exe` não abre, ou pede para instalar o .NET | Pacote leve sem o .NET 10 Desktop Runtime | Instale o runtime ou use o pacote completo |
| "pg_dump não encontrado" | Sem PostgreSQL na máquina e sem `pgsql\bin` | Embuta o pg_dump (2.2) ou informe a pasta em Configurações |
| "pg_dump terminou com código -1073741515" | Falta uma DLL: em geral o **Visual C++ Redistributable**, ou um arquivo de `pgsql\bin` | Instale o VC++ Redistributable x64 e confira os 9 arquivos |
| "aborting because of server version mismatch" | `pg_dump` mais antigo que o servidor | Use um `pg_dump` da mesma versão do servidor ou mais novo |
| "password authentication failed" | Senha errada, ou banco copiado de outra máquina | Edite o servidor e informe a senha novamente |
| "no pg_hba.conf entry for host" | Servidor não libera o IP do Bakko | Ajuste o `pg_hba.conf` (seção 5) |
| "Connection refused" / timeout | Porta fechada ou `listen_addresses` | Veja a seção 5 e o firewall |
| Funciona no "Executar agora", mas o agendado falha ao gravar | Destino em pasta de rede ou sem permissão para o Sistema Local | Use um disco local como destino |
| Os agendamentos não rodam | Serviço parado ou não instalado | **Configurações** → veja o status do serviço e inicie |

Para investigar, os logs ficam em **Configurações → Abrir logs** (`C:\ProgramData\Bakko\logs`).
