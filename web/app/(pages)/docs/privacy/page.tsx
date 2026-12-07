"use client";

export default function PrivacyPolicy() {
    return (
        <main className="h-full pb-28">
            <section className="flex flex-col max-w-7xl mx-auto w-full px-5 mt-10 py-20 gap-5">
                <h1 className="font-bold text-5xl md:text-6xl text-primary">
                    Informace o ochraně osobních údajů
                </h1>
                <span className="text-gray-800 dark:text-gray-300 max-w-2xl text-lg leading-relaxed">
                    Fourway pomáhá s vyhledáváním spojení a zastávek veřejné dopravy. Níže
                    vysvětlujeme, jaké údaje při používání služby zpracováváme a jak s nimi
                    nakládáme.
                </span>
            </section>

            <section className="flex flex-col max-w-3xl mr-auto max-w-7xl mx-auto w-full px-5">
                <div className="max-w-3xl space-y-12 text-gray-700 dark:text-gray-300 leading-relaxed">

                    <div className="space-y-3">
                        <h2 className="text-3xl font-bold text-gray-900 dark:text-white">
                            1. Obecně
                        </h2>
                        <p>
                            Tyto zásady se vztahují na webovou aplikaci Fourway. Aplikaci lze
                            používat bez vytvoření účtu; pro běžné vyhledávání po vás
                            nepožadujeme jméno, e-mail ani jiné přímé identifikační údaje.
                            Údaje zadané při hledání spojení se odešlou našemu serveru, aby
                            mohl vyhledat a zobrazit odpovídající zastávky a spoje.
                        </p>
                        <p className="text-sm text-gray-500 pt-1">
                            Správcem osobních údajů je provozovatel služby Fourway.
                        </p>
                    </div>

                    <div className="space-y-3">
                        <h2 className="text-3xl font-bold text-gray-900 dark:text-white">
                            2. Jaká data zpracováváme
                        </h2>
                        <ul className="list-disc pl-5 space-y-2">
                            <li>
                                <strong className="text-gray-900 dark:text-white">Provozní údaje:</strong> Při
                                komunikaci se serverem se mohou zpracovávat technické údaje běžné
                                pro provoz webu, například IP adresa, čas požadavku, navštívená
                                adresa a informace o prohlížeči. Slouží k doručení výsledků,
                                zabezpečení a řešení provozních chyb; uchovávají se pouze po dobu
                                nezbytnou pro tyto účely.
                            </li>
                            <li>
                                <strong className="text-gray-900 dark:text-white">Poloha:</strong> Pokud
                                povolíte prohlížeči přístup k poloze, použije ji Fourway k nalezení
                                blízkých zastávek. Přístup můžete kdykoli odebrat v nastavení
                                prohlížeče. Aplikace polohu neukládá jako součást uživatelského
                                profilu.
                            </li>
                            <li>
                                <strong className="text-gray-900 dark:text-white">Úložiště prohlížeče:</strong> Nastavení
                                a případné uložené oblíbené zastávky či historie hledání mohou být
                                uloženy v úložišti vašeho prohlížeče. Tato data zůstávají v daném
                                prohlížeči; smazat je můžete v jeho nastavení nebo vymazáním dat
                                webu.
                            </li>
                        </ul>
                    </div>

                    <div className="space-y-3">
                        <h2 className="text-3xl font-bold text-gray-900 dark:text-white">
                            3. Cookies a analytika
                        </h2>
                        <p>
                            Aplikace může využívat úložiště prohlížeče pro její nastavení a
                            předvolby popsané výše. Nepoužíváme reklamní cookies ani cookies pro
                            sledování napříč weby. Pokud se v budoucnu nasadí analytické nebo
                            jiné nepovinné cookies, budou tyto zásady aktualizovány a případný
                            souhlas vyžádán před jejich použitím.
                        </p>
                    </div>

                    <div className="space-y-3">
                        <h2 className="text-3xl font-bold text-gray-900 dark:text-white">
                            4. Vaše práva
                        </h2>
                        <p>
                            Podle okolností máte právo požadovat přístup k osobním údajům, jejich
                            opravu nebo výmaz, omezit jejich zpracování, vznést námitku nebo
                            podat stížnost u Úřadu pro ochranu osobních údajů (ÚOOÚ). Údaje
                            uložené pouze ve vašem prohlížeči můžete odstranit sami v jeho
                            nastavení. Pro uplatnění práv kontaktujte provozovatele služby
                            Fourway.
                        </p>
                    </div>

                    <p className="text-sm text-gray-400 pt-6 border-t border-gray-200 dark:border-gray-800">
                        Poslední aktualizace: 5. prosince 2026
                    </p>

                </div>
            </section>
        </main>
    );
}