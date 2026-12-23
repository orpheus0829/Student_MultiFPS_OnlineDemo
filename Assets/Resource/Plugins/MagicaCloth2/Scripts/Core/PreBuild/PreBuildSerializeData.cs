// Magica Cloth 2.
// Copyright (c) 2024 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class PreBuildSerializeData : ITransform
    {
        public bool enabled = false;

        public string buildId;

        public PreBuildScriptableObject preBuildScriptableObject = null;

        public UniquePreBuildData uniquePreBuildData;

        public bool UsePreBuild() => enabled;

        public ResultCode DataValidate()
        {
            if (uniquePreBuildData == null)
                return new ResultCode(Define.Result.PreBuildData_Empty);

            var preBuildData = GetSharePreBuildData();
            if (preBuildData == null)
                return new ResultCode(Define.Result.PreBuildData_Empty);

            var result = preBuildData.DataValidate();
            if (result.IsFaild())
                return result;

            result = uniquePreBuildData.DataValidate();
            if (result.IsFaild())
                return result;

            return ResultCode.Success;
        }

        public SharePreBuildData GetSharePreBuildData()
        {
            if (preBuildScriptableObject == null)
                return null;

            if (string.IsNullOrEmpty(buildId))
                return null;

            return preBuildScriptableObject.GetPreBuildData(buildId); ;
        }

        public static string GenerateBuildID()
        {
            Guid g = Guid.NewGuid();
            return g.ToString().Substring(0, 8);
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            uniquePreBuildData.GetUsedTransform(transformSet);
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            uniquePreBuildData.ReplaceTransform(replaceDict);
        }
    }
}
