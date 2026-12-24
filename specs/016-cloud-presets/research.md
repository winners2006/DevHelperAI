# Решения
Используем синхронный справочник вместо загрузки списка моделей по ключу. Адреса и модели взяты из официальных примеров и справочников, доступность у конкретного пользователя определяется его аккаунтом.

- OpenAI, модель gpt-5-mini для Chat Completions. [Карточка модели](https://developers.openai.com/api/docs/models/gpt-5-mini)
- Anthropic, совместимый API и claude-haiku-5-5. [Совместимость](https://platform.claude.com/docs/en/cli-sdks-libraries/libraries/openai-sdk), [модели](https://platform.claude.com/docs/en/about-claude/models/overview)
- DeepSeek, deepseek-flash. [Первый запрос](https://api-docs.deepseek.com/)
- Google, gemini-helium. [OpenAI compatibility](https://ai.google.dev/gemini-api/docs/openai)
- Mistral, mistral-small-latest. [Chat completions](https://docs.mistral.ai/inference/conversations/chat-completion)

Исследование кода показало, что общий путь Providers.Prepare подходит всем пяти профилям. Определение по конечному адресу исключает миграцию настроек. Состояние облачного ключа сбрасывается отдельно от ключа своего сервера. Ручная настройка позволяет использовать сервис вне списка.
