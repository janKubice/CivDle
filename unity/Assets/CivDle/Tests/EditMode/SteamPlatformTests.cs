#nullable enable
using System;
using System.IO;
using System.Linq;
using CivDle.App.Platform;
using CivDle.Core.Content;
using CivDle.UI;
using NUnit.Framework;
using Steamworks;
using UnityEngine;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Steam (docs/unity/04-roadmapa.md, F6 bod 2) bez běžícího Steamu: co jde
    /// ověřit předem, hlášky Workshopu ve všech jazycích a to, že hra bez
    /// Steamu nespadne. Steam se v testech nespouští — hráčův klient by
    /// ukazoval „hraje CivDle".
    /// </summary>
    public sealed class SteamPlatformTests
    {
        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));

        [Test]
        public void EveryWorkshopMessageIsTranslated()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var keys = new[]
            {
                EResult.k_EResultInsufficientPrivilege, EResult.k_EResultTimeout, EResult.k_EResultNotLoggedOn,
                EResult.k_EResultLimitExceeded, EResult.k_EResultFileNotFound, EResult.k_EResultAccessDenied,
                EResult.k_EResultIOFailure,
            }.Select(SteamWorkshopUpload.ResultKey)
                .Concat(new[]
                {
                    "workshop.error.noTitle", "workshop.error.previewTooBig", "workshop.publish", "workshop.done",
                    "workshop.uploading", "workshop.legalAgreement",
                })
                .Distinct();

            foreach (string key in keys)
            {
                foreach (var language in content.Languages.All)
                {
                    Assert.IsTrue(language.Strings.ContainsKey(key), $"'{key}' chybí v jazyce {language.Id}");
                }
            }
        }

        [Test]
        public void AnUnknownSteamFailureGetsTheGeneralSentence()
        {
            Assert.AreEqual("workshop.error.generic", SteamWorkshopUpload.ResultKey(EResult.k_EResultBusy));
            Assert.AreEqual("workshop.error.banned", SteamWorkshopUpload.ResultKey(EResult.k_EResultInsufficientPrivilege));
        }

        [Test]
        public void WhatCanBeCheckedBeforeUploadingIsCheckedAtOnce()
        {
            string folder = Path.Combine(Path.GetTempPath(), $"civdle-workshop-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            try
            {
                Assert.AreEqual("workshop.error.noFolder", SteamWorkshopUpload.CheckInput(Path.Combine(folder, "neni"), "Mod", ""));
                Assert.AreEqual("workshop.error.noTitle", SteamWorkshopUpload.CheckInput(folder, "  ", ""));

                string preview = Path.Combine(folder, "preview.png");
                File.WriteAllBytes(preview, new byte[SteamWorkshopUpload.MaxPreviewBytes + 1]);
                Assert.AreEqual("workshop.error.previewTooBig", SteamWorkshopUpload.CheckInput(folder, "Mod", preview));

                File.WriteAllBytes(preview, new byte[16]);
                Assert.IsNull(SteamWorkshopUpload.CheckInput(folder, "Mod", preview));
                Assert.IsNull(SteamWorkshopUpload.CheckInput(folder, "Mod", Path.Combine(folder, "bez-nahledu.png")), "náhled je volitelný");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Test]
        public void WithoutSteamAnUploadEndsWithASentenceNotACrash()
        {
            string folder = Path.Combine(Path.GetTempPath(), $"civdle-workshop-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            using var upload = new SteamWorkshopUpload(5045220);
            try
            {
                Assert.IsFalse(upload.Begin(folder, "Mod", "popis", ""));
                Assert.AreEqual(UploadStage.Failed, upload.Stage);
                Assert.AreEqual("workshop.error.noSteam", upload.Error);
                Assert.IsFalse(upload.IsRunning);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Test]
        public void AFriendsAvatarBecomesASpriteRowByRow()
        {
            // 2×1: červený a průhledný modrý pixel — pořadí bajtů RGBA jako ze Steamu.
            var sprite = SteamFriendsSource.ToSprite(new byte[] { 255, 0, 0, 255, 0, 0, 255, 128 }, 2, 1);

            Assert.AreEqual(2, sprite.Width);
            Assert.AreEqual(1, sprite.Height);
            Assert.AreEqual(new Logic.Primitives.Rgba(255, 0, 0, 255), sprite.At(0, 0));
            Assert.AreEqual(new Logic.Primitives.Rgba(0, 0, 255, 128), sprite.At(1, 0));
        }
    }
}
