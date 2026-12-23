// Magica Cloth 2.
// Copyright (c) 2024 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using UnityEngine;

namespace MagicaCloth2
{
    [CreateAssetMenu(fileName = "Data", menuName = "MagicaCloth2/PreBuildScriptableObject")]
    public class PreBuildScriptableObject : ScriptableObject
    {
        public List<SharePreBuildData> sharePreBuildDataList = new List<SharePreBuildData>();

        public bool HasPreBuildData(string buildId)
        {
            return GetPreBuildData(buildId) != null;
        }

        public SharePreBuildData GetPreBuildData(string buildId)
        {
            foreach (var sdata in sharePreBuildDataList)
            {
                if (sdata.CheckBuildId(buildId))
                    return sdata;
            }

            return null;
        }

        public void AddPreBuildData(SharePreBuildData sdata)
        {
            int index = sharePreBuildDataList.FindIndex(x => x.buildId == sdata.buildId);
            if (index >= 0)
                sharePreBuildDataList[index] = sdata;
            else
                sharePreBuildDataList.Add(sdata);
        }

        public void Warmup()
        {
            if (Application.isPlaying == false)
                return;

            sharePreBuildDataList.ForEach(sdata =>
            {
                MagicaManager.PreBuild.RegisterPreBuildData(sdata, false);
            });
        }
    }
}
