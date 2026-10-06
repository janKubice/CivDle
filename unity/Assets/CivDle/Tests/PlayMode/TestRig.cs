#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Spuštění PlayMode testu se zaručeným úklidem, který smí čekat.
    ///
    /// <para><b>Proč:</b> ve <c>finally</c> korutiny nejde <c>yield</c> — scéna
    /// se tam dala jen začít uvolňovat a služby (atlas) se uvolnily dřív, než
    /// zmizela. Další test pak zdědil scénu, která kreslila z uvolněného atlasu
    /// („key '__pixel' was not present"), a padal za cizí chybu.</para>
    ///
    /// <para>Vnořené korutiny (<c>yield return WaitFor(...)</c>) se rozbalují
    /// tady, ne v běhovém prostředí testů — jinak by výjimka z nich obešla úklid.</para>
    /// </summary>
    internal static class TestRig
    {
        /// <summary>Scény hry, které test mohl načíst.</summary>
        private static readonly string[] GameScenes = { "Boot", "Menu", "Game" };

        /// <summary>Proběhne tělo testu, pak vždy úklid; selhání těla se ohlásí až po úklidu.</summary>
        public static IEnumerator Run(IEnumerator body, Func<IEnumerator> cleanup)
        {
            Exception? failure = null;
            var stack = new Stack<IEnumerator>();
            stack.Push(body);
            while (stack.Count > 0)
            {
                object? current;
                try
                {
                    if (!stack.Peek().MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }

                    current = stack.Peek().Current;
                }
                catch (Exception error)
                {
                    failure = error;
                    break;
                }

                if (current is IEnumerator nested)
                {
                    stack.Push(nested);
                    continue;
                }

                yield return current;
            }

            var tidy = cleanup();
            while (tidy.MoveNext())
            {
                yield return tidy.Current;
            }

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        /// <summary>
        /// Vypne a uvolní scény hry a počká, až zmizí — teprve pak se smějí uvolnit
        /// služby, ze kterých kreslily.
        /// </summary>
        public static IEnumerator UnloadGameScenes()
        {
            var empty = SceneManager.CreateScene($"Empty after test {Guid.NewGuid():N}");
            SceneManager.SetActiveScene(empty);
            var unloading = new List<AsyncOperation>();
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || Array.IndexOf(GameScenes, scene.name) < 0)
                {
                    continue;
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    root.SetActive(false);
                }

                if (SceneManager.UnloadSceneAsync(scene) is { } operation)
                {
                    unloading.Add(operation);
                }
            }

            foreach (var operation in unloading)
            {
                while (!operation.isDone)
                {
                    yield return null;
                }
            }
        }
    }
}
