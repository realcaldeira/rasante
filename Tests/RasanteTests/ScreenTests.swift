import Testing

/// Um de cada vez: tudo que aparece na tela divide a mesma thread, e um atrasaria o tempo medido do outro.
@Suite(.serialized) enum ScreenTests {}
