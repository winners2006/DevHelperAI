# Контракт
Локально POST http://127.0.0.1:11434/api/chat, stream=false, think=false, keep_alive=0, ограниченный контекст. Ответ message.content.
Облако и свой сервер используют POST на HTTPS-адрес базы с добавлением /chat/completions. Для тестового сервера на 127.0.0.1 разрешён HTTP. Ключ Bearer необязателен для своего сервера. Запрос содержит model, messages, stream=false. Ответ choices[0].message.content. Не выполнять команды, при ошибке формата не применять изменения. Ожидается JSON с kind (summary/tasks/check), reason, body. Нет автоматического повтора или перехода к иному режиму.
