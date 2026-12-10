# Meet Touch

Faz os ícones do touchpad de colaboração da Dell funcionarem no Google Meet, como já funcionam no Zoom e no Teams.

- Ao entrar em uma reunião do Meet, os ícones do touchpad acendem.
- Tocar em um ícone liga ou desliga o microfone e a câmera, abre o chat ou inicia a apresentação.
- Mudar o microfone ou a câmera pelo Meet atualiza a luz do ícone.
- Ao sair da reunião, os ícones apagam e o touchpad volta a funcionar com o Zoom e o Teams.

> [!WARNING]
> Este projeto não é oficial e não tem relação com a Dell ou o Google. Ele usa uma parte interna do Dell Optimizer, sem documentação pública, e pode parar de funcionar depois de uma atualização do Dell Optimizer. Se o notebook for gerenciado pela sua empresa, confirme se você pode instalar esse tipo de ferramenta.

## Como funciona

O projeto tem duas partes, e as duas precisam estar instaladas:

1. **Extensão do Chrome.** Acompanha a aba do Meet: sabe quando você está em uma reunião, se o microfone e a câmera estão ligados, e clica nos botões do Meet quando você toca no touchpad.
2. **Programa Meet Touch.** Fica como um ícone na bandeja do Windows, ao lado do relógio, e controla o touchpad. Ele inicia sozinho quando você entra no Windows.

A extensão e o programa conversam apenas dentro do próprio computador, sem internet.

O touchpad só pode ser controlado por um programa de cada vez, e normalmente quem o controla é o Dell Optimizer. Por isso, quando uma reunião do Meet começa, o Meet Touch pausa o Dell Optimizer e assume o touchpad. Quando a reunião termina, ele devolve o touchpad e religa o Dell Optimizer.

```text
Aba do Google Meet  <-->  Extensão do Chrome  <-->  Meet Touch (bandeja)  <-->  Touchpad
```

## Requisitos

| Item | Observação |
|---|---|
| Notebook Dell com touchpad de colaboração | O touchpad com ícones de microfone, câmera, chat e compartilhar. É opcional em alguns modelos |
| Touchpad de colaboração habilitado na BIOS | Se ele funciona no Zoom ou no Teams, já está habilitado |
| Dell Optimizer | Já vem instalado nos notebooks compatíveis |
| Windows 11 | |
| Google Chrome | |
| Permissão de administrador | Só para instalar |

Testado no Dell Pro 14 Premium (PA14250), com Windows 11 Pro e Dell Optimizer 6.3.3.0 e 6.3.7.0.

## Instalação

### 1. Confira se o touchpad funciona

Abra uma chamada no Zoom ou no Teams de desktop e veja se os ícones do touchpad acendem. Se não acenderem, o problema está no hardware ou na Dell, e o Meet Touch não vai resolver.

### 2. Baixe o pacote

Na página de [Releases](https://github.com/marcelohero1/meet-touch/releases/latest), baixe o arquivo `MeetTouch-<versão>.zip` e extraia em qualquer pasta.

### 3. Instale o programa

1. Feche o Zoom e o Teams.
2. Dê dois cliques em **`Instalar.cmd`** e aceite o pedido de permissão de administrador.
   - Se o Windows avisar que o arquivo veio da internet, clique em **Mais informações** > **Executar assim mesmo**. O programa não tem assinatura digital.
3. O instalador verifica o notebook. Se aparecer `Notebook compativel`, responda **S** para continuar.

O instalador:

- copia o programa e a extensão para `C:\Program Files\MeetTouchBridge`;
- faz o programa iniciar sozinho quando você entra no Windows;
- cria o atalho **Meet Touch** no Menu Iniciar;
- coloca o ícone na bandeja, ao lado do relógio.

Depois da instalação, a pasta extraída do ZIP pode ser apagada.

### 4. Carregue a extensão no Chrome

1. No Chrome, abra `chrome://extensions`. Use o perfil do Chrome em que você entra nas reuniões.
2. Ative o **Modo do desenvolvedor**, no canto superior direito.
3. Clique em **Carregar sem compactação** e escolha a pasta `C:\Program Files\MeetTouchBridge\extension`. O instalador já deixa esse caminho copiado, é só colar com `Ctrl + V`.
4. Confira se o ID mostrado no cartão da extensão é `idfmmjpjaplbmjljdpehapnnlhiiphpd`.

### 5. Teste

1. Entre em uma reunião do Meet. Se a aba do Meet já estava aberta, aperte `F5` antes.
2. Em poucos segundos, os ícones do touchpad acendem e o ícone do Meet Touch na bandeja fica verde.
3. Toque nos ícones de microfone, câmera, chat e compartilhar.
4. Saia da reunião e veja se os ícones apagam.

## Uso no dia a dia

Não é preciso fazer nada: entre na reunião do Meet e o touchpad passa a controlar o Meet.

### Ícone na bandeja

| Cor | Significado |
|---|---|
| Cinza | Aguardando uma reunião do Meet |
| Verde | Touchpad controlando o Meet |
| Vermelho | Não foi possível assumir o touchpad. Um aviso do Windows mostra o motivo |

Clique no ícone para ver o estado. Com o botão direito, abre o menu:

- **Devolver o touchpad à Dell:** libera o touchpad até o fim da reunião atual, por exemplo para usar o Zoom ou o Teams ao mesmo tempo.
- **Abrir o log:** mostra o histórico do programa, útil para resolver problemas.
- **Sair:** devolve o touchpad e fecha o programa. Para abrir de novo, use o atalho **Meet Touch** no Menu Iniciar, ou entre de novo no Windows.

Se o ícone estiver escondido na seta `^` da bandeja, mude em **Configurações** > **Personalização** > **Barra de tarefas** > **Outros ícones da bandeja do sistema**.

### Atalhos de teclado

A extensão também traz atalhos que funcionam mesmo com o Chrome em segundo plano, inclusive em notebooks sem o touchpad de colaboração:

| Atalho | Ação |
|---|---|
| `Ctrl + Shift + 1` | Liga ou desliga o microfone |
| `Ctrl + Shift + 2` | Liga ou desliga a câmera |
| `Ctrl + Shift + 3` | Abre ou fecha o chat |
| `Ctrl + Shift + 4` | Levanta ou abaixa a mão |

Para eles funcionarem fora do Chrome, abra `chrome://extensions/shortcuts` e mude cada atalho do Meet Touch Controls para **Global**.

## Atualizar

1. Baixe o ZIP da versão nova em [Releases](https://github.com/marcelohero1/meet-touch/releases/latest) e rode o `Instalar.cmd` de novo.
2. Em `chrome://extensions`, clique no botão de recarregar da extensão Meet Touch Controls.
3. Aperte `F5` na aba do Meet.

## Desinstalar

1. Dê dois cliques em **`Desinstalar.cmd`**, que vem no ZIP. Se você apagou a pasta, baixe o ZIP de novo. O programa é removido e o touchpad volta para a Dell.
2. Remova a extensão em `chrome://extensions`.

## Problemas comuns

O histórico do programa fica em `C:\ProgramData\MeetTouchBridge\bridge.log`, ou em **Abrir o log** no menu do ícone.

| Sintoma | O que fazer |
|---|---|
| Nenhum ícone na bandeja | O programa não está rodando. Abra o atalho **Meet Touch** no Menu Iniciar, ou confira a seta `^` da bandeja |
| Ícones do touchpad não acendem e o log não mostra `Reuniao iniciada` | Aperte `F5` na aba do Meet e confira se a extensão está ativa no mesmo perfil do Chrome |
| O log mostra `Conexao recusada` | A extensão carregada não tem o ID `idfmmjpjaplbmjljdpehapnnlhiiphpd`. Carregue a pasta `C:\Program Files\MeetTouchBridge\extension` |
| Ícone vermelho, ou o log mostra `Init falhou` | Outro programa está usando o touchpad, ou o recurso está desativado na BIOS. Se começou depois de uma atualização do Dell Optimizer, abra uma issue com o log |
| Zoom ou Teams sem ícones depois de uma reunião no Meet | Reinicie o notebook. Isso religa tudo da Dell |
| **!** no ícone da extensão | Recarregue a aba do Meet, ou confira se o Meet está aberto no mesmo perfil do Chrome |
| **?** no ícone da extensão | O botão do Meet não foi reconhecido. O Google pode ter mudado a página do Meet. Abra uma issue |

## Limitações

- Durante uma reunião do Meet, os ícones do touchpad não funcionam no Zoom e no Teams.
- Ainda não foi testado o que acontece se o notebook suspender durante uma reunião.
- O programa roda com permissão de administrador, porque precisa pausar o Dell Optimizer. Ele só aceita conexões do próprio computador e da extensão do projeto.

## Para desenvolvedores

### Estrutura

| Pasta | Conteúdo |
|---|---|
| `extension/` | Extensão do Chrome (Manifest V3): leitura do Meet, atalhos globais e conexão com o programa |
| `bridge/` | Código do programa (`MeetTouchBridge.cs`), executável, ícone e scripts de compilação, instalação e remoção |
| `package/` | Arquivos da raiz do ZIP: `Instalar.cmd`, `Desinstalar.cmd` e `LEIA-ME.txt` |
| `scripts/check-notebook.ps1` | Verifica se um notebook é compatível, sem alterar nada |
| `scripts/package.ps1` | Compila o programa e gera o ZIP de distribuição em `dist/` |
| `tests/` | Testes com touchpad e Meet simulados |
| `diagnostics/` | Testes usados na investigação da DLL, guardados só como referência. Têm um endereço de dispositivo fixo, do notebook usado no desenvolvimento |

### Detalhes técnicos

```text
Google Meet (aba do Chrome)
    |  content.js lê o estado da reunião e clica nos botões
    v
Extensão (background.js)
    |  WebSocket local, 127.0.0.1:51888
    v
MeetTouchBridge.exe (bandeja, privilégio elevado)
    |  P/Invoke
    v
CollaborationTouchpadPlugin.CTPAgent.dll (Dell Optimizer)
    |
    v
Touchpad de colaboração
```

- A DLL só aceita um processo por vez. A cada reunião, o programa para o serviço `DellTechHub` e encerra o processo da Dell que carregou a DLL, porque esse processo continua vivo depois que o serviço para. No Dell Optimizer 6.3.3 era o `DellEnterpriseClientFrameworkSubAgent`, e a partir do 6.3.7 é o `DellOptimizer`. O programa procura qualquer processo da Dell com a DLL carregada, para não depender do nome.
- No fim da reunião, ele apaga os ícones, libera a DLL e religa o `DellTechHub`, que recria os processos da Dell.
- Se a extensão ficar 40 segundos sem enviar o estado, o programa devolve o touchpad.
- Se não conseguir assumir o touchpad, tenta de novo depois de 1 minuto, e o intervalo dobra a cada falha, até 10 minutos.
- O programa só aceita conexões WebSocket com a origem `chrome-extension://<ID>`. O ID é fixado pelo campo `key` do `manifest.json` e passado ao programa na instalação. Uma cópia da extensão sem esse campo tem outro ID; nesse caso, instale com `bridge\install.ps1 -ExtensionId <ID>`.
- A detecção da reunião depende dos rótulos dos botões do Meet, principalmente do botão de sair da chamada. Se o Google mudar esses rótulos, ajuste `extension/content.js`.
- O nome do serviço, os nomes conhecidos dos processos e o caminho da DLL estão em `bridge/MeetTouchBridge.cs`.

### Compilar e empacotar

O programa é compilado com o `csc.exe` do .NET Framework 4, que já vem no Windows. O código precisa ser compatível com C# 5.

```powershell
# Só o executável
powershell -ExecutionPolicy Bypass -File .\bridge\build.ps1

# Executável e ZIP de distribuição em dist\
powershell -ExecutionPolicy Bypass -File .\scripts\package.ps1
```

A versão vem de `extension/manifest.json` e precisa ser igual à de `AssemblyVersion` em `bridge/MeetTouchBridge.cs`. O `package.ps1` confere isso.

Para instalar direto do código, sem o ZIP, rode `bridge\install.ps1` em um terminal de administrador.

Opções do executável:

| Opção | Uso |
|---|---|
| `--extension-id=<ID>` | Obrigatória. ID da extensão aceita |
| `--no-tray` | Roda sem o ícone na bandeja |
| `--simulate` | Usa um touchpad simulado na porta 51889, sem ícone. Usado nos testes |
| `--export-icon=<arquivo>` | Grava o ícone do programa em um `.ico` |

### Testes

Os testes usam touchpad e Meet simulados e não acionam o hardware. Compile o programa antes:

```powershell
powershell -ExecutionPolicy Bypass -File .\tests\bridge-test.ps1 -Exe .\bridge\MeetTouchBridge.exe
```

Para testar a extensão, abra `tests/extension-mock.html` no Chrome. O resultado aparece no título da página.
