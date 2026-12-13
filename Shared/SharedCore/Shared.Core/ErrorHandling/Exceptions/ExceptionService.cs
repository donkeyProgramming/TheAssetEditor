namespace Shared.Core.ErrorHandling.Exceptions
{
    public interface IExceptionService
    {
        ExceptionInformation Create(Exception e);
    }

    class ExceptionService : IExceptionService
    {
        private readonly IEnumerable<IExceptionInformationProvider> _informationProviders;


        public ExceptionService(IEnumerable<IExceptionInformationProvider> informationProviders)
        {
            _informationProviders = informationProviders;

        }

        public ExceptionInformation Create(Exception e)
        {
            var exceptionList = UnrollException(e);
            var extendedException = new ExceptionInformation
            {
                ExceptionInfo = exceptionList.ToArray(),
                Exception = e,
            };

            foreach (var provider in _informationProviders)
            {
                // A plugin can add a provider. This runs while an error is being reported, so a second one can't get out.
                try
                {
                    provider.HydrateExcetion(extendedException);
                }
                catch (Exception providerException)
                {
                    Logging.CreateStatic(typeof(ExceptionService)).Here().Error(providerException, $"{provider.GetType().FullName} couldn't add its part of the error report");
                }
            }

            return extendedException;
        }


        static List<ExceptionInstance> UnrollException(Exception e)
        {
            var output = new List<ExceptionInstance>();

            var innerE = e;
            while (innerE != null)
            {
                var splitTrace = new string[0];
                if (innerE.StackTrace != null)
                    splitTrace = innerE.StackTrace.Split("\n");

                output.Add(new ExceptionInstance(innerE.Message, splitTrace));
                innerE = innerE.InnerException;
            }

            return output;
        }
    }
}
