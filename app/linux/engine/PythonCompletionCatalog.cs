using System;
using System.Collections.Generic;
using System.Linq;

namespace TouchTypingStudio;

// Snapshots of the public, discoverable API. Independence from the system Python
// keeps Linux and Windows exercises identical and gives them offline completion.
// Metadata: CPython 3.14.4, NumPy 2.5.5, Matplotlib 3.11.2.
internal static class PythonCompletionCatalog
{
    private static readonly Dictionary<string, PythonSuggestion[]> Symbols = new(StringComparer.Ordinal)
    {
        ["builtins"] = Members(
            ("class", "ArithmeticError AssertionError AttributeError BaseException BaseExceptionGroup BlockingIOError"),
            ("class", "BrokenPipeError BufferError BytesWarning ChildProcessError ConnectionAbortedError ConnectionError"),
            ("class", "ConnectionRefusedError ConnectionResetError DeprecationWarning EOFError EncodingWarning"),
            ("class", "EnvironmentError Exception ExceptionGroup FileExistsError FileNotFoundError FloatingPointError"),
            ("class", "FutureWarning GeneratorExit IOError ImportError ImportWarning IndentationError IndexError"),
            ("class", "InterruptedError IsADirectoryError KeyError KeyboardInterrupt LookupError MemoryError"),
            ("class", "ModuleNotFoundError NameError NotADirectoryError NotImplementedError OSError OverflowError"),
            ("class", "PendingDeprecationWarning PermissionError ProcessLookupError PythonFinalizationError RecursionError"),
            ("class", "ReferenceError ResourceWarning RuntimeError RuntimeWarning StopAsyncIteration StopIteration"),
            ("class", "SyntaxError SyntaxWarning SystemError SystemExit TabError TimeoutError TypeError UnboundLocalError"),
            ("class", "UnicodeDecodeError UnicodeEncodeError UnicodeError UnicodeTranslateError UnicodeWarning UserWarning"),
            ("class", "ValueError Warning ZeroDivisionError bool bytearray bytes classmethod complex dict enumerate filter"),
            ("class", "float frozenset int list map memoryview object property range reversed set slice staticmethod str"),
            ("class", "super tuple type zip"),
            ("function", "abs aiter all anext any ascii bin breakpoint callable chr compile copyright credits delattr dir"),
            ("function", "divmod eval exec exit format getattr globals hasattr hash help hex id input isinstance issubclass"),
            ("function", "iter len license locals max min next oct open ord pow print quit repr round setattr sorted sum vars"),
            ("keyword", "and as assert async await break class continue def del elif else except finally for from global if"),
            ("keyword", "import in is lambda nonlocal not or pass raise return try while with yield"),
            ("variable", "Ellipsis False NotImplemented True")),
        ["list"] = Members(
            ("method", "__add__ __class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__"),
            ("method", "__ne__ __reduce__ __repr__ __reversed__ __setitem__ __str__ append clear copy count extend index"),
            ("method", "insert pop remove reverse sort"),
            ("property", "__class__")),
        ["dict"] = Members(
            ("method", "__class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__ __ne__"),
            ("method", "__reduce__ __repr__ __reversed__ __setitem__ __str__ clear copy fromkeys get items keys pop popitem"),
            ("method", "setdefault update values"),
            ("property", "__class__")),
        ["set"] = Members(
            ("method", "__class_getitem__ __contains__ __eq__ __getstate__ __iter__ __len__ __ne__ __reduce__ __repr__"),
            ("method", "__str__ add clear copy difference difference_update discard intersection intersection_update"),
            ("method", "isdisjoint issubset issuperset pop remove symmetric_difference symmetric_difference_update union"),
            ("method", "update"),
            ("property", "__class__")),
        ["tuple"] = Members(
            ("method", "__add__ __class_getitem__ __contains__ __eq__ __getitem__ __getnewargs__ __getstate__ __hash__"),
            ("method", "__iter__ __len__ __ne__ __reduce__ __repr__ __str__ count index"),
            ("property", "__class__")),
        ["str"] = Members(
            ("method", "__add__ __contains__ __eq__ __getitem__ __getnewargs__ __getstate__ __hash__ __iter__ __len__"),
            ("method", "__ne__ __reduce__ __repr__ __str__ capitalize casefold center count encode endswith expandtabs find"),
            ("method", "format format_map index isalnum isalpha isascii isdecimal isdigit isidentifier islower isnumeric"),
            ("method", "isprintable isspace istitle isupper join ljust lower lstrip maketrans partition removeprefix"),
            ("method", "removesuffix replace rfind rindex rjust rpartition rsplit rstrip split splitlines startswith strip"),
            ("method", "swapcase title translate upper zfill"),
            ("property", "__class__")),
        ["int"] = Members(
            ("method", "__add__ __eq__ __getnewargs__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__"),
            ("method", "as_integer_ratio bit_count bit_length conjugate from_bytes is_integer to_bytes"),
            ("property", "__class__ denominator imag numerator real")),
        ["float"] = Members(
            ("method", "__add__ __eq__ __getnewargs__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__"),
            ("method", "as_integer_ratio conjugate from_number fromhex hex is_integer"),
            ("property", "__class__ imag real")),
        ["range"] = Members(
            ("method", "__contains__ __eq__ __getitem__ __getstate__ __hash__ __iter__ __len__ __ne__ __reduce__ __repr__"),
            ("method", "__reversed__ __str__ count index"),
            ("property", "__class__ start step stop")),
        ["bytes"] = Members(
            ("method", "__add__ __contains__ __eq__ __getitem__ __getnewargs__ __getstate__ __hash__ __iter__ __len__"),
            ("method", "__ne__ __reduce__ __repr__ __str__ capitalize center count decode endswith expandtabs find fromhex"),
            ("method", "hex index isalnum isalpha isascii isdigit islower isspace istitle isupper join ljust lower lstrip"),
            ("method", "maketrans partition removeprefix removesuffix replace rfind rindex rjust rpartition rsplit rstrip"),
            ("method", "split splitlines startswith strip swapcase title translate upper zfill"),
            ("property", "__class__")),
        ["complex"] = Members(
            ("method", "__add__ __eq__ __getnewargs__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ conjugate"),
            ("method", "from_number"),
            ("property", "__class__ imag real")),
        ["pathlib"] = Members(
            ("class", "Path PosixPath PurePath PurePosixPath PureWindowsPath UnsupportedOperation WindowsPath")),
        ["pathlib.Path"] = Members(
            ("method", "__eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ absolute as_posix as_uri chmod copy"),
            ("method", "copy_into cwd exists expanduser from_uri full_match glob group hardlink_to home is_absolute"),
            ("method", "is_block_device is_char_device is_dir is_fifo is_file is_junction is_mount is_relative_to"),
            ("method", "is_reserved is_socket is_symlink iterdir joinpath lchmod lstat match mkdir move move_into open"),
            ("method", "owner read_bytes read_text readlink relative_to rename replace resolve rglob rmdir samefile stat"),
            ("method", "symlink_to touch unlink walk with_name with_segments with_stem with_suffix write_bytes write_text"),
            ("module", "parser"),
            ("property", "__class__ anchor drive info name parent parents parts root stem suffix suffixes")),
        ["json"] = Members(
            ("class", "JSONDecodeError JSONDecoder JSONEncoder"),
            ("function", "dump dumps load loads")),
        ["csv"] = Members(
            ("class", "Dialect DictReader DictWriter Error Sniffer excel excel_tab unix_dialect"),
            ("function", "field_size_limit get_dialect list_dialects reader register_dialect unregister_dialect writer"),
            ("variable", "QUOTE_ALL QUOTE_MINIMAL QUOTE_NONE QUOTE_NONNUMERIC QUOTE_NOTNULL QUOTE_STRINGS")),
        ["io"] = Members(
            ("class", "BlockingIOError BufferedIOBase BufferedRWPair BufferedRandom BufferedReader BufferedWriter BytesIO"),
            ("class", "FileIO IOBase IncrementalNewlineDecoder RawIOBase Reader StringIO TextIOBase TextIOWrapper"),
            ("class", "UnsupportedOperation Writer"),
            ("function", "open open_code text_encoding"),
            ("variable", "DEFAULT_BUFFER_SIZE SEEK_CUR SEEK_END SEEK_SET")),
        ["io.StringIO"] = Members(
            ("method", "__eq__ __getstate__ __hash__ __iter__ __ne__ __reduce__ __repr__ __str__ close detach fileno flush"),
            ("method", "getvalue isatty read readable readline readlines seek seekable tell truncate writable write"),
            ("method", "writelines"),
            ("property", "__class__ __dict__ closed encoding errors line_buffering newlines")),
        ["io.TextIOWrapper"] = Members(
            ("method", "__eq__ __getstate__ __hash__ __iter__ __ne__ __reduce__ __repr__ __str__ close detach fileno flush"),
            ("method", "isatty read readable readline readlines reconfigure seek seekable tell truncate writable write"),
            ("method", "writelines"),
            ("property", "__class__ __dict__ buffer closed encoding errors line_buffering name newlines write_through")),
        ["datetime"] = Members(
            ("class", "date datetime time timedelta timezone tzinfo"),
            ("variable", "MAXYEAR MINYEAR UTC")),
        ["datetime.date"] = Members(
            ("method", "__add__ __eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ ctime fromisocalendar"),
            ("method", "fromisoformat fromordinal fromtimestamp isocalendar isoformat isoweekday replace strftime strptime"),
            ("method", "timetuple today toordinal weekday"),
            ("property", "__class__ day max min month resolution year")),
        ["datetime.datetime"] = Members(
            ("method", "__add__ __eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ astimezone combine ctime"),
            ("method", "date dst fromisocalendar fromisoformat fromordinal fromtimestamp isocalendar isoformat isoweekday"),
            ("method", "now replace strftime strptime time timestamp timetuple timetz today toordinal tzname"),
            ("method", "utcfromtimestamp utcnow utcoffset utctimetuple weekday"),
            ("property", "__class__ day fold hour max microsecond min minute month resolution second tzinfo year")),
        ["datetime.timedelta"] = Members(
            ("method", "__add__ __eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ total_seconds"),
            ("property", "__class__ days max microseconds min resolution seconds")),
        ["math"] = Members(
            ("function", "acos acosh asin asinh atan atan2 atanh cbrt ceil comb copysign cos cosh degrees dist erf erfc exp"),
            ("function", "exp2 expm1 fabs factorial floor fma fmod frexp fsum gamma gcd hypot isclose isfinite isinf isnan"),
            ("function", "isqrt lcm ldexp lgamma log log10 log1p log2 modf nextafter perm pow prod radians remainder sin sinh"),
            ("function", "sqrt sumprod tan tanh trunc ulp"),
            ("variable", "e inf nan pi tau")),
        ["collections"] = Members(
            ("class", "ChainMap Counter OrderedDict UserDict UserList UserString defaultdict deque"),
            ("function", "namedtuple")),
        ["collections.Counter"] = Members(
            ("method", "__add__ __class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__"),
            ("method", "__ne__ __reduce__ __repr__ __reversed__ __setitem__ __str__ clear copy elements fromkeys get items"),
            ("method", "keys most_common pop popitem setdefault subtract total update values"),
            ("property", "__class__ __dict__")),
        ["itertools"] = Members(
            ("class", "accumulate batched chain combinations combinations_with_replacement compress count cycle dropwhile"),
            ("class", "filterfalse groupby islice pairwise permutations product repeat starmap takewhile zip_longest"),
            ("function", "tee")),
        ["collections.deque"] = Members(
            ("method", "__add__ __class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__"),
            ("method", "__ne__ __reduce__ __repr__ __reversed__ __setitem__ __str__ append appendleft clear copy count"),
            ("method", "extend extendleft index insert pop popleft remove reverse rotate"),
            ("property", "__class__ maxlen")),
        ["collections.defaultdict"] = Members(
            ("method", "__class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__ __ne__"),
            ("method", "__reduce__ __repr__ __reversed__ __setitem__ __str__ clear copy fromkeys get items keys pop popitem"),
            ("method", "setdefault update values"),
            ("property", "__class__ default_factory")),
        ["argparse"] = Members(
            ("class", "Action ArgumentDefaultsHelpFormatter ArgumentError ArgumentParser ArgumentTypeError"),
            ("class", "BooleanOptionalAction FileType HelpFormatter MetavarTypeHelpFormatter Namespace"),
            ("class", "RawDescriptionHelpFormatter RawTextHelpFormatter"),
            ("variable", "ONE_OR_MORE OPTIONAL PARSER REMAINDER SUPPRESS ZERO_OR_MORE")),
        ["argparse.ArgumentParser"] = Members(
            ("method", "__eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ add_argument add_argument_group"),
            ("method", "add_mutually_exclusive_group add_subparsers convert_arg_line_to_args error exit format_help"),
            ("method", "format_usage get_default parse_args parse_intermixed_args parse_known_args"),
            ("method", "parse_known_intermixed_args print_help print_usage register set_defaults"),
            ("property", "__class__ __dict__")),
        ["configparser"] = Members(
            ("class", "BasicInterpolation ConfigParser ConverterMapping DuplicateOptionError DuplicateSectionError"),
            ("class", "ExtendedInterpolation Interpolation InterpolationDepthError InterpolationError"),
            ("class", "InterpolationMissingOptionError InterpolationSyntaxError InvalidWriteError"),
            ("class", "MissingSectionHeaderError MultilineContinuationError NoOptionError NoSectionError ParsingError"),
            ("class", "RawConfigParser SectionProxy UnnamedSectionDisabledError"),
            ("variable", "DEFAULTSECT MAX_INTERPOLATION_DEPTH UNNAMED_SECTION")),
        ["configparser.ConfigParser"] = Members(
            ("method", "__class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__ __ne__"),
            ("method", "__reduce__ __repr__ __setitem__ __str__ add_section clear defaults get getboolean getfloat getint"),
            ("method", "has_option has_section items keys options optionxform pop popitem read read_dict read_file"),
            ("method", "read_string remove_option remove_section sections set setdefault update values write"),
            ("property", "BOOLEAN_STATES NONSPACECRE OPTCRE OPTCRE_NV SECTCRE __class__ __dict__ converters")),
        ["unittest"] = Members(
            ("class", "FunctionTestCase SkipTest TestCase TestLoader TestResult TestSuite TextTestResult TextTestRunner"),
            ("class", "main"),
            ("function", "addModuleCleanup doModuleCleanups enterModuleContext expectedFailure installHandler registerResult"),
            ("function", "removeHandler removeResult skip skipIf skipUnless"),
            ("variable", "defaultTestLoader")),
        ["unittest.TestCase"] = Members(
            ("class", "failureException"),
            ("method", "__eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ addClassCleanup addCleanup"),
            ("method", "addTypeEqualityFunc assertAlmostEqual assertCountEqual assertDictEqual assertEndsWith assertEqual"),
            ("method", "assertFalse assertGreater assertGreaterEqual assertHasAttr assertIn assertIs assertIsInstance"),
            ("method", "assertIsNone assertIsNot assertIsNotNone assertIsSubclass assertLess assertLessEqual"),
            ("method", "assertListEqual assertLogs assertMultiLineEqual assertNoLogs assertNotAlmostEqual assertNotEndsWith"),
            ("method", "assertNotEqual assertNotHasAttr assertNotIn assertNotIsInstance assertNotIsSubclass assertNotRegex"),
            ("method", "assertNotStartsWith assertRaises assertRaisesRegex assertRegex assertSequenceEqual assertSetEqual"),
            ("method", "assertStartsWith assertTrue assertTupleEqual assertWarns assertWarnsRegex countTestCases debug"),
            ("method", "defaultTestResult doClassCleanups doCleanups enterClassContext enterContext fail id run setUp"),
            ("method", "setUpClass shortDescription skipTest subTest tearDown tearDownClass"),
            ("property", "__class__ __dict__ longMessage maxDiff")),
        ["numpy"] = Members(
            ("class", "bool bool_ broadcast busdaycalendar byte bytes_ cdouble character clongdouble complex128 complex256"),
            ("class", "complex64 complexfloating csingle datetime64 double dtype errstate finfo flatiter flexible float128"),
            ("class", "float16 float32 float64 floating generic half iinfo inexact int16 int32 int64 int8 int_ intc"),
            ("class", "integer intp long longdouble longlong matrix memmap ndarray ndenumerate ndindex nditer number"),
            ("class", "object_ poly1d recarray record short signedinteger single str_ timedelta64 ubyte ufunc uint uint16"),
            ("class", "uint32 uint64 uint8 uintc uintp ulong ulonglong unsignedinteger ushort vectorize void"),
            ("function", "abs absolute acos acosh add all allclose amax amin angle any append apply_along_axis"),
            ("function", "apply_over_axes arange arccos arccosh arcsin arcsinh arctan arctan2 arctanh argmax argmin"),
            ("function", "argpartition argsort argwhere around array array2string array_equal array_equiv array_repr"),
            ("function", "array_split array_str asanyarray asarray asarray_chkfinite ascontiguousarray asfortranarray asin"),
            ("function", "asinh asmatrix astype atan atan2 atanh atleast_1d atleast_2d atleast_3d average bartlett base_repr"),
            ("function", "binary_repr bincount bitwise_and bitwise_count bitwise_invert bitwise_left_shift bitwise_not"),
            ("function", "bitwise_or bitwise_right_shift bitwise_xor blackman block bmat broadcast_arrays broadcast_shapes"),
            ("function", "broadcast_to busday_count busday_offset can_cast cbrt ceil choose clip column_stack common_type"),
            ("function", "compress concat concatenate conj conjugate convolve copy copysign copyto corrcoef correlate cos"),
            ("function", "cosh count_nonzero cov cross cumprod cumsum cumulative_prod cumulative_sum datetime_as_string"),
            ("function", "datetime_data deg2rad degrees delete diag diag_indices diag_indices_from diagflat diagonal diff"),
            ("function", "digitize divide divmod dot dsplit dstack ediff1d einsum einsum_path empty empty_like equal exp exp2"),
            ("function", "expand_dims expm1 extract eye fabs fill_diagonal fix flatnonzero flip fliplr flipud float_power"),
            ("function", "floor floor_divide fmax fmin fmod format_float_positional format_float_scientific frexp from_dlpack"),
            ("function", "frombuffer fromfile fromfunction fromiter frompyfunc fromregex fromstring full full_like gcd"),
            ("function", "genfromtxt geomspace get_include get_printoptions getbufsize geterr geterrcall gradient greater"),
            ("function", "greater_equal hamming hanning heaviside histogram histogram2d histogram_bin_edges histogramdd"),
            ("function", "hsplit hstack hypot i0 identity imag indices info inner insert interp intersect1d invert is_busday"),
            ("function", "isclose iscomplex iscomplexobj isdtype isfinite isfortran isin isinf isnan isnat isneginf isposinf"),
            ("function", "isreal isrealobj isscalar issubdtype iterable ix_ kaiser kron lcm ldexp left_shift less less_equal"),
            ("function", "lexsort linspace load loadtxt log log10 log1p log2 logaddexp logaddexp2 logical_and logical_not"),
            ("function", "logical_or logical_xor logspace mask_indices matmul matrix_transpose matvec max maximum"),
            ("function", "may_share_memory mean median meshgrid min min_scalar_type minimum mintypecode mod modf moveaxis"),
            ("function", "multiply nan_to_num nanargmax nanargmin nancumprod nancumsum nanmax nanmean nanmedian nanmin"),
            ("function", "nanpercentile nanprod nanquantile nanstd nansum nanvar ndim negative nested_iters nextafter nonzero"),
            ("function", "not_equal ones ones_like outer packbits pad partition percentile permute_dims piecewise place poly"),
            ("function", "polyadd polyder polydiv polyfit polyint polymul polysub polyval positive pow power printoptions"),
            ("function", "prod promote_types ptp put put_along_axis putmask quantile rad2deg radians ravel ravel_multi_index"),
            ("function", "real real_if_close reciprocal remainder repeat require reshape resize result_type right_shift rint"),
            ("function", "roll rollaxis roots rot90 round save savetxt savez savez_compressed searchsorted select"),
            ("function", "set_printoptions setbufsize setdiff1d seterr seterrcall setxor1d shape shares_memory show_config"),
            ("function", "show_runtime sign signbit sin sinc sinh size sort sort_complex spacing split sqrt square squeeze"),
            ("function", "stack std subtract sum swapaxes take take_along_axis tan tanh tensordot test tile trace transpose"),
            ("function", "trapezoid tri tril tril_indices tril_indices_from trim_zeros triu triu_indices triu_indices_from"),
            ("function", "true_divide trunc typename union1d unique unique_all unique_counts unique_inverse unique_values"),
            ("function", "unpackbits unravel_index unstack unwrap vander var vdot vecdot vecmat vsplit vstack where zeros"),
            ("function", "zeros_like"),
            ("module", "dtypes emath exceptions fft lib linalg ma random typing"),
            ("variable", "False_ ScalarType True_ c_ e euler_gamma index_exp inf little_endian mgrid nan ogrid pi r_ s_"),
            ("variable", "sctypeDict typecodes")),
        ["numpy.ndarray"] = Members(
            ("method", "__add__ __class_getitem__ __contains__ __delitem__ __eq__ __getitem__ __getstate__ __iter__ __len__"),
            ("method", "__ne__ __reduce__ __repr__ __setitem__ __str__ all any argmax argmin argpartition argsort astype"),
            ("method", "byteswap choose clip compress conj conjugate copy cumprod cumsum diagonal dot dump dumps fill"),
            ("method", "flatten getfield item max mean min nonzero partition prod put ravel repeat reshape resize round"),
            ("method", "searchsorted setfield setflags sort squeeze std sum swapaxes take to_device tobytes tofile tolist"),
            ("method", "trace transpose var view"),
            ("property", "T __class__ base ctypes data device dtype flags flat imag itemsize mT nbytes ndim real shape size"),
            ("property", "strides")),
        ["numpy.linalg"] = Members(
            ("class", "LinAlgError"),
            ("function", "cholesky cond cross det diagonal eig eigh eigvals eigvalsh inv lstsq matmul matrix_norm"),
            ("function", "matrix_power matrix_rank matrix_transpose multi_dot norm outer pinv qr slogdet solve svd svdvals"),
            ("function", "tensordot tensorinv tensorsolve trace vecdot vector_norm")),
        ["numpy.random"] = Members(
            ("class", "BitGenerator Generator MT19937 PCG64 PCG64DXSM Philox RandomState SFC64 SeedSequence"),
            ("function", "beta binomial bytes chisquare choice default_rng dirichlet exponential f gamma geometric get_state"),
            ("function", "gumbel hypergeometric laplace logistic lognormal logseries multinomial multivariate_normal"),
            ("function", "negative_binomial noncentral_chisquare noncentral_f normal pareto permutation poisson power rand"),
            ("function", "randint randn random random_integers random_sample ranf rayleigh sample seed set_state shuffle"),
            ("function", "standard_cauchy standard_exponential standard_gamma standard_normal standard_t triangular uniform"),
            ("function", "vonmises wald weibull zipf")),
        ["numpy.random.Generator"] = Members(
            ("method", "__eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ beta binomial bytes chisquare"),
            ("method", "choice dirichlet exponential f gamma geometric gumbel hypergeometric integers laplace logistic"),
            ("method", "lognormal logseries multinomial multivariate_hypergeometric multivariate_normal negative_binomial"),
            ("method", "noncentral_chisquare noncentral_f normal pareto permutation permuted poisson power random rayleigh"),
            ("method", "shuffle spawn standard_cauchy standard_exponential standard_gamma standard_normal standard_t"),
            ("method", "triangular uniform vonmises wald weibull zipf"),
            ("property", "__class__ bit_generator")),
        ["numpy.fft"] = Members(
            ("function", "fft fft2 fftfreq fftn fftshift hfft ifft ifft2 ifftn ifftshift ihfft irfft irfft2 irfftn rfft rfft2"),
            ("function", "rfftfreq rfftn")),
        ["matplotlib.pyplot"] = Members(
            ("class", "Annotation Arrow AxLine Axes Circle Colormap Figure FigureBase Line2D Normalize Polygon Rectangle"),
            ("class", "Subplot Text"),
            ("function", "acorr angle_spectrum annotate arrow autoscale autumn axes axhline axhspan axis axline axvline"),
            ("function", "axvspan bar bar_label barbs barh bone box boxplot broken_barh cla clabel clf clim close cohere"),
            ("function", "colorbar colormaps connect contour contourf cool copper csd delaxes disconnect draw"),
            ("function", "draw_if_interactive ecdf errorbar eventplot figaspect figimage figlegend fignum_exists figtext"),
            ("function", "figure fill fill_between fill_betweenx findobj flag gca gcf gci get get_cmap"),
            ("function", "get_current_fig_manager get_figlabels get_fignums get_plot_commands getp ginput gray grid"),
            ("function", "grouped_bar hexbin hist hist2d hlines hot hsv imread imsave imshow inferno install_repl_displayhook"),
            ("function", "ioff ion isinteractive jet legend locator_params loglog magma magnitude_spectrum margins matshow"),
            ("function", "minorticks_off minorticks_on new_figure_manager nipy_spectral pause pcolor pcolormesh"),
            ("function", "phase_spectrum pie pie_label pink plasma plot polar prism psd quiver quiverkey rc rc_context"),
            ("function", "rcdefaults rgrids savefig sca scatter sci semilogx semilogy set_cmap set_loglevel setp show"),
            ("function", "specgram spring spy stackplot stairs stem step streamplot subplot subplot2grid subplot_mosaic"),
            ("function", "subplot_tool subplots subplots_adjust summer suptitle switch_backend table text thetagrids"),
            ("function", "tick_params ticklabel_format tight_layout title tricontour tricontourf tripcolor triplot twinx"),
            ("function", "twiny uninstall_repl_displayhook violinplot viridis vlines waitforbuttonpress winter xcorr xkcd"),
            ("function", "xlabel xlim xscale xticks ylabel ylim yscale yticks"),
            ("variable", "color_sequences")),
        ["matplotlib.axes.Axes"] = Members(
            ("class", "ArtistList"),
            ("method", "__eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ acorr add_artist add_callback"),
            ("method", "add_child_axes add_collection add_container add_image add_line add_patch add_table angle_spectrum"),
            ("method", "annotate apply_aspect arrow autoscale autoscale_view axhline axhspan axis axline axvline axvspan"),
            ("method", "bar bar_label barbs barh boxplot broken_barh bxp can_pan can_zoom cla clabel clear cohere contains"),
            ("method", "contains_point contour contourf convert_xunits convert_yunits csd drag_pan draw draw_artist ecdf"),
            ("method", "end_pan errorbar eventplot fill fill_between fill_betweenx findobj format_coord format_cursor_data"),
            ("method", "format_xdata format_ydata get_adjustable get_agg_filter get_alpha get_anchor get_animated"),
            ("method", "get_aspect get_autoscale_on get_autoscalex_on get_autoscaley_on get_axes_locator get_axisbelow"),
            ("method", "get_box_aspect get_children get_clip_box get_clip_on get_clip_path get_cursor_data get_data_ratio"),
            ("method", "get_default_bbox_extra_artists get_facecolor get_fc get_figure get_forward_navigation_events"),
            ("method", "get_frame_on get_gid get_gridspec get_images get_in_layout get_label get_legend"),
            ("method", "get_legend_handles_labels get_lines get_mouseover get_navigate get_navigate_mode get_path_effects"),
            ("method", "get_picker get_position get_rasterization_zorder get_rasterized get_shared_x_axes get_shared_y_axes"),
            ("method", "get_sketch_params get_snap get_subplotspec get_tightbbox get_title get_transform"),
            ("method", "get_transformed_clip_path_and_affine get_url get_visible get_window_extent get_xaxis"),
            ("method", "get_xaxis_text1_transform get_xaxis_text2_transform get_xaxis_transform get_xbound get_xgridlines"),
            ("method", "get_xinverted get_xlabel get_xlim get_xmajorticklabels get_xmargin get_xminorticklabels get_xscale"),
            ("method", "get_xticklabels get_xticklines get_xticks get_yaxis get_yaxis_text1_transform"),
            ("method", "get_yaxis_text2_transform get_yaxis_transform get_ybound get_ygridlines get_yinverted get_ylabel"),
            ("method", "get_ylim get_ymajorticklabels get_ymargin get_yminorticklabels get_yscale get_yticklabels"),
            ("method", "get_yticklines get_yticks get_zorder grid grouped_bar has_data have_units hexbin hist hist2d hlines"),
            ("method", "imshow in_axes indicate_inset indicate_inset_zoom inset_axes invert_xaxis invert_yaxis"),
            ("method", "is_transform_set label_outer legend locator_params loglog magnitude_spectrum margins matshow"),
            ("method", "minorticks_off minorticks_on pchanged pcolor pcolorfast pcolormesh phase_spectrum pick pickable pie"),
            ("method", "pie_label plot properties psd quiver quiverkey redraw_in_frame relim remove remove_callback"),
            ("method", "reset_position scatter secondary_xaxis secondary_yaxis semilogx semilogy set set_adjustable"),
            ("method", "set_agg_filter set_alpha set_anchor set_animated set_aspect set_autoscale_on set_autoscalex_on"),
            ("method", "set_autoscaley_on set_axes_locator set_axis_off set_axis_on set_axisbelow set_box_aspect"),
            ("method", "set_clip_box set_clip_on set_clip_path set_facecolor set_fc set_figure"),
            ("method", "set_forward_navigation_events set_frame_on set_gid set_in_layout set_label set_mouseover"),
            ("method", "set_navigate set_navigate_mode set_path_effects set_picker set_position set_prop_cycle"),
            ("method", "set_rasterization_zorder set_rasterized set_sketch_params set_snap set_subplotspec set_title"),
            ("method", "set_transform set_url set_visible set_xbound set_xinverted set_xlabel set_xlim set_xmargin"),
            ("method", "set_xscale set_xticklabels set_xticks set_ybound set_yinverted set_ylabel set_ylim set_ymargin"),
            ("method", "set_yscale set_yticklabels set_yticks set_zorder sharex sharey specgram spy stackplot stairs"),
            ("method", "start_pan stem step streamplot table text tick_params ticklabel_format tricontour tricontourf"),
            ("method", "tripcolor triplot twinx twiny update update_datalim update_from violin violinplot vlines xaxis_date"),
            ("method", "xaxis_inverted xcorr yaxis_date yaxis_inverted"),
            ("property", "__class__ __dict__ artists axes collections figure images lines mouseover name patches stale"),
            ("property", "sticky_edges tables texts use_sticky_edges viewLim zorder")),
        ["matplotlib.figure.Figure"] = Members(
            ("method", "__eq__ __getstate__ __hash__ __ne__ __reduce__ __repr__ __str__ add_artist add_axes add_axobserver"),
            ("method", "add_callback add_gridspec add_subfigure add_subplot align_labels align_titles align_xlabels"),
            ("method", "align_ylabels autofmt_xdate clear clf colorbar contains convert_xunits convert_yunits delaxes draw"),
            ("method", "draw_artist draw_without_rendering figimage findobj format_cursor_data gca get_agg_filter get_alpha"),
            ("method", "get_animated get_axes get_children get_clip_box get_clip_on get_clip_path get_constrained_layout"),
            ("method", "get_constrained_layout_pads get_cursor_data get_default_bbox_extra_artists get_dpi get_edgecolor"),
            ("method", "get_facecolor get_figheight get_figure get_figwidth get_frameon get_gid get_in_layout get_label"),
            ("method", "get_layout_engine get_linewidth get_mouseover get_path_effects get_picker get_rasterized"),
            ("method", "get_size_inches get_sketch_params get_snap get_suptitle get_supxlabel get_supylabel"),
            ("method", "get_tight_layout get_tightbbox get_transform get_transformed_clip_path_and_affine get_url"),
            ("method", "get_visible get_window_extent get_zorder ginput have_units is_transform_set legend pchanged pick"),
            ("method", "pickable properties remove remove_callback savefig sca set set_agg_filter set_alpha set_animated"),
            ("method", "set_canvas set_clip_box set_clip_on set_clip_path set_constrained_layout"),
            ("method", "set_constrained_layout_pads set_dpi set_edgecolor set_facecolor set_figheight set_figure"),
            ("method", "set_figwidth set_frameon set_gid set_in_layout set_label set_layout_engine set_linewidth"),
            ("method", "set_mouseover set_path_effects set_picker set_rasterized set_size_inches set_sketch_params set_snap"),
            ("method", "set_tight_layout set_transform set_url set_visible set_zorder show subfigures subplot_mosaic"),
            ("method", "subplots subplots_adjust suptitle supxlabel supylabel text tight_layout update update_from"),
            ("method", "waitforbuttonpress"),
            ("property", "__class__ __dict__ axes dpi figure frameon mouseover number stale sticky_edges zorder")),
    };

    // Keep call-only practice independent of the wider editor catalog (which
    // also contains keywords, exceptions, site helpers and third-party APIs).
    private static readonly Dictionary<string, PythonSuggestion[]> Calls = new(StringComparer.Ordinal)
    {
        ["builtins"] = Symbols["builtins"].Where(item =>
            item.Kind == "function" && item.Name is not ("copyright" or "credits" or "exit" or "license" or "quit") ||
            item.Kind == "class" && char.IsLower(item.Name[0]))
            .Select(item => new PythonSuggestion(item.Name, "function")).ToArray()
    };

    static PythonCompletionCatalog()
    {
        foreach (string type in new[] { "list", "dict", "set", "tuple", "str", "int", "float", "range", "bytes", "complex" })
            Calls[type] = For(type).Where(item => item.Kind == "method" && !item.Name.StartsWith('_')).ToArray();
        Calls["frozenset"] = Calls["set"].Where(item => item.Name is "copy" or "difference" or "intersection" or
            "isdisjoint" or "issubset" or "issuperset" or "symmetric_difference" or "union").ToArray();
    }

    internal static PythonSuggestion[] StrictCalls(string name) =>
        Calls.TryGetValue(name, out var suggestions) ? suggestions : [];

    internal static PythonSuggestion[] For(string name) =>
        Symbols.TryGetValue(name, out var suggestions) ? suggestions : [];

    private static PythonSuggestion[] Members(params (string Kind, string Names)[] groups) =>
        groups.SelectMany(group => group.Names.Split(' ').Select(name => new PythonSuggestion(name, group.Kind))).ToArray();
}
